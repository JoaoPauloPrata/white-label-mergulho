using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using AzuliaWhiteLabel.Application.Integrations;
using AzuliaWhiteLabel.Domain.Common;
using AzuliaWhiteLabel.Domain.Integrations;
using Microsoft.Extensions.Logging;

namespace AzuliaWhiteLabel.Infrastructure.Integrations.Tecnofit;

/// <summary>
/// Tecnofit connector (task 124), ported from azulia-integracao-evo (<c>ClienteTecnofit</c>, <c>TecnofitMapeador</c>),
/// with the fix of 2026-12-07: no <c>order</c>/<c>sort</c> on <c>/v1/customers</c> (the real API answered 422).
/// <list type="bullet">
///   <item><b>Auth:</b> <c>POST /v1/auth/login</c> with API_KEY + API_SECRET gives a Bearer with an expiry, kept between
///   runs (<see cref="TecnofitTokenCache"/>); a 401 midway forces one new login. Multi-company keys send the unit in
///   <c>X-Company-Id</c>.</item>
///   <item><b>Limit:</b> <see cref="TecnofitRateLimiter"/> before every request, shared by all schools.</item>
///   <item><b>Categories:</b> modalities. A modality becomes plans (<c>/v1/contracts</c>, all of them, sold or not).</item>
///   <item><b>Students:</b> the contract status only comes from <c>/v1/customers/{id}/contracts</c>, one request per
///   person. Customers whose own status guarantees no contract (<see cref="NoContractStatuses"/>) are skipped, except
///   the ones already linked, reported inactive without a call. A school of 500 takes minutes: the run goes on in the
///   background and reports progress.</item>
/// </list>
/// </summary>
internal sealed class TecnofitConnector(
    IHttpClientFactory httpClients, TecnofitRateLimiter limiter, TecnofitTokenCache tokens, ILogger<TecnofitConnector> logger,
    TimeProvider clock) : IVendorConnector
{
    public const string HttpClientName = "vendor-tecnofit";
    public const string BaseUrl = "https://integracao.tecnofit.com.br/";
    public const int PageSize = 100;
    internal const int MaxPages = 500;

    /// <summary>
    /// Contract statuses that count as a current enrollment (allowlist). Out: blocked, cancelled, finished (the same cut
    /// as EVO). In: pendingPayment (an overdue instalment does not end the contract; the academy can stop the child at
    /// the turnstile) and waitingStart (bought, starts soon).
    /// </summary>
    internal static readonly HashSet<string> CurrentStatuses = new(StringComparer.Ordinal)
    {
        "active", "onleave", "pendingpayment", "waitingstart"
    };

    /// <summary>Customer statuses that guarantee no current contract: they save the contracts request. Anything else asks.</summary>
    internal static readonly HashSet<string> NoContractStatuses = new(StringComparer.Ordinal)
    {
        "cancelled", "nocontract", "prospect", "pass"
    };

    internal TimeSpan RetryWait { get; init; } = TimeSpan.FromSeconds(30);

    public IntegrationVendor Vendor => IntegrationVendor.Tecnofit;

    public async Task<Result<VendorAccountInfo>> TestAsync(VendorCredential credential, CancellationToken ct)
    {
        var page = await Client(credential).PageAsync<TecnofitCustomer>("v1/customers?type=customer&status=active&page=1&limit=1", ct);
        if (page.IsFailure) return Result.Failure<VendorAccountInfo>(page.Error);
        return Result.Success(new VendorAccountInfo(page.Value.Meta?.Total ?? page.Value.Data?.Count, false, null));
    }

    public async Task<Result<IReadOnlyList<VendorCategory>>> ListCategoriesAsync(VendorCredential credential, CancellationToken ct)
    {
        var modalities = await Client(credential).PagesAsync<TecnofitModality>(p => $"v1/modalities?page={p}&limit={PageSize}", ct);
        if (modalities.IsFailure) return Result.Failure<IReadOnlyList<VendorCategory>>(modalities.Error);
        return Result.Success<IReadOnlyList<VendorCategory>>(modalities.Value
            .Where(m => m.Id is > 0 && !string.IsNullOrWhiteSpace(m.Name))
            .DistinctBy(m => m.Id)
            .Select(m => new VendorCategory(m.Id!.Value.ToString(CultureInfo.InvariantCulture), m.Name!.Trim(), false))
            .OrderBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList());
    }

    public async Task<Result<IReadOnlyList<VendorStudent>>> ListStudentsAsync(
        VendorCredential credential, VendorListRequest request, CancellationToken ct)
    {
        var modalities = request.Categories.Select(c => long.TryParse(c, out var id) ? id : 0).ToHashSet();
        if (modalities.Count == 0 || modalities.Contains(0)) return Result.Failure<IReadOnlyList<VendorStudent>>(IntegrationErrors.CategoryNotFound);

        var client = Client(credential);
        var plans = await client.PagesAsync<TecnofitPlan>(p => $"v1/contracts?page={p}&limit={PageSize}", ct);
        if (plans.IsFailure) return Result.Failure<IReadOnlyList<VendorStudent>>(plans.Error);
        var inScope = plans.Value.Where(p => p.Id is > 0 && p.Modality?.Id is { } m && modalities.Contains(m)).Select(p => p.Id!.Value).ToHashSet();
        if (inScope.Count == 0) return Result.Failure<IReadOnlyList<VendorStudent>>(IntegrationErrors.CategoryNotFound);

        var customers = await client.PagesAsync<TecnofitCustomer>(p => $"v1/customers?type=customer&page={p}&limit={PageSize}", ct);
        if (customers.IsFailure) return Result.Failure<IReadOnlyList<VendorStudent>>(customers.Error);
        var company = CompanyId(credential);
        var people = customers.Value
            .Where(c => c.Id is > 0 && !string.IsNullOrWhiteSpace(c.Name) && (company is null || c.Company?.Id is null || c.Company.Id == company))
            .DistinctBy(c => c.Id)
            .ToList();

        var students = new List<VendorStudent>();
        var toAsk = people.Where(c => !NoContractStatuses.Contains(VendorText.Normalize(c.Status))).ToList();
        foreach (var customer in people.Except(toAsk))
            if (request.KnownPersonIds.Contains(Id(customer)))
                students.Add(ToStudent(customer, null, active: false, phone: null));

        for (var i = 0; i < toAsk.Count; i++)
        {
            request.Progress?.Report(new VendorProgress(i, toAsk.Count));
            var customer = toAsk[i];
            var contracts = await client.PagesAsync<TecnofitCustomerContract>(
                p => $"v1/customers/{Id(customer)}/contracts?page={p}&limit={PageSize}", ct);
            if (contracts.IsFailure) return Result.Failure<IReadOnlyList<VendorStudent>>(contracts.Error);
            if (ContractInScope(contracts.Value, inScope) is not { } contract) continue;

            var active = IsCurrent(contract);
            // Tecnofit has no guardian; the phone comes from /contacts, asked only for someone who may become a student.
            string? phone = null;
            if (active && !request.KnownPersonIds.Contains(Id(customer)))
            {
                var contacts = await client.PagesAsync<TecnofitContact>(p => $"v1/customers/{Id(customer)}/contacts?page={p}&limit={PageSize}", ct);
                if (contacts.IsFailure) return Result.Failure<IReadOnlyList<VendorStudent>>(contacts.Error);
                phone = FirstPhone(contacts.Value);
            }
            students.Add(ToStudent(customer, contract, active, phone));
        }
        request.Progress?.Report(new VendorProgress(toAsk.Count, toAsk.Count));
        return Result.Success<IReadOnlyList<VendorStudent>>(students);
    }

    private TecnofitClient Client(VendorCredential credential) => new(
        new VendorHttp(httpClients.CreateClient(HttpClientName), "Tecnofit", logger, clock)
        {
            RetryWait = RetryWait, BeforeEach = limiter.WaitAsync
        },
        credential, tokens, clock);

    private static long? CompanyId(VendorCredential credential)
        => long.TryParse(credential["companyId"], out var id) && id > 0 ? id : null;

    private static string Id(TecnofitCustomer customer) => customer.Id!.Value.ToString(CultureInfo.InvariantCulture);

    // ── Mapping (pure) ───────────────────────────────────────────────────────

    internal static VendorStudent ToStudent(TecnofitCustomer customer, TecnofitCustomerContract? contract, bool active, string? phone) => new(
        Id(customer), customer.Name!.Trim(), VendorText.Date(customer.Birthday), active, null, phone, VendorText.Clean(customer.Email),
        VendorText.Gender(customer.Gender), VendorText.Date(contract?.StartDate));

    internal static TecnofitCustomerContract? ContractInScope(IEnumerable<TecnofitCustomerContract> contracts, IReadOnlySet<long> plans)
    {
        TecnofitCustomerContract? found = null;
        foreach (var contract in contracts)
        {
            if (contract.ContractId is not { } plan || !plans.Contains(plan)) continue;
            if (IsCurrent(contract)) return contract;
            found ??= contract;
        }
        return found;
    }

    internal static bool IsCurrent(TecnofitCustomerContract contract) => CurrentStatuses.Contains(VendorText.Normalize(contract.Status));

    /// <summary>
    /// Contact types are not enumerated by the documentation: a type that means phone, or else a contact with just
    /// enough digits to be a number with area code.
    /// </summary>
    internal static string? FirstPhone(IEnumerable<TecnofitContact> contacts)
    {
        var list = contacts.Where(c => !string.IsNullOrWhiteSpace(c.Contact)).ToList();
        var byType = list.FirstOrDefault(c => VendorText.Normalize(c.Type) is var type
            && (type.Contains("cel") || type.Contains("fone") || type.Contains("phone") || type.Contains("tel") || type.Contains("whats")));
        return byType?.Contact!.Trim()
               ?? list.Select(c => c.Contact!.Trim()).FirstOrDefault(c => !c.Contains('@') && c.Count(char.IsAsciiDigit) is >= 10 and <= 13);
    }

    /// <summary>HTTP of one run: login, Bearer, the unit header and the paging.</summary>
    private sealed class TecnofitClient(VendorHttp http, VendorCredential credential, TecnofitTokenCache tokens, TimeProvider clock)
    {
        private readonly long? _company = CompanyId(credential);

        public async Task<Result<TecnofitPage<T>>> PageAsync<T>(string route, CancellationToken ct)
        {
            var token = await TokenAsync(forceLogin: false, ct);
            if (token.IsFailure) return Result.Failure<TecnofitPage<T>>(token.Error);

            var response = await GetAsync(route, token.Value, ct);
            if (response.Status == HttpStatusCode.Unauthorized)
            {
                // Token expired early or revoked: one new login.
                token = await TokenAsync(forceLogin: true, ct);
                if (token.IsFailure) return Result.Failure<TecnofitPage<T>>(token.Error);
                response = await GetAsync(route, token.Value, ct);
            }
            if (response.Result.IsFailure) return Result.Failure<TecnofitPage<T>>(response.Result.Error);

            var root = response.Result.Value;
            if (root.ValueKind != JsonValueKind.Object
                || (root.TryGetProperty("data", out var data) && data.ValueKind is not (JsonValueKind.Array or JsonValueKind.Null)))
                return Result.Failure<TecnofitPage<T>>(IntegrationErrors.VendorBadResponse);
            try
            {
                return root.Deserialize<TecnofitPage<T>>(VendorHttp.Json) is { } page
                    ? Result.Success(page)
                    : Result.Failure<TecnofitPage<T>>(IntegrationErrors.VendorBadResponse);
            }
            catch (JsonException)
            {
                return Result.Failure<TecnofitPage<T>>(IntegrationErrors.VendorBadResponse);
            }
        }

        /// <summary>Every page or a failure (Lock A). <c>meta.pages</c> ends it; without it, a short page does.</summary>
        public async Task<Result<List<T>>> PagesAsync<T>(Func<int, string> route, CancellationToken ct)
        {
            var all = new List<T>();
            for (var page = 1; page <= MaxPages; page++)
            {
                var result = await PageAsync<T>(route(page), ct);
                if (result.IsFailure) return Result.Failure<List<T>>(result.Error);
                var items = result.Value.Data ?? [];
                all.AddRange(items.Where(i => i is not null));
                var last = result.Value.Meta?.Pages is { } pages ? page >= pages : items.Count < PageSize;
                if (last || items.Count == 0) return Result.Success(all);
            }
            return Result.Failure<List<T>>(IntegrationErrors.VendorTooLarge);
        }

        private Task<VendorResponse> GetAsync(string route, string token, CancellationToken ct) => http.SendAsync(() =>
        {
            var message = new HttpRequestMessage(HttpMethod.Get, new Uri(BaseUrl + route));
            message.Headers.Accept.ParseAdd("application/json");
            message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            if (_company is { } company) message.Headers.Add("X-Company-Id", company.ToString(CultureInfo.InvariantCulture));
            return message;
        }, ct);

        private async Task<Result<string>> TokenAsync(bool forceLogin, CancellationToken ct)
        {
            var (key, secret) = (credential["apiKey"], credential["apiSecret"]);
            if (!forceLogin && tokens.Get(key, secret, _company, clock.GetUtcNow()) is { } kept) return Result.Success(kept);
            tokens.Forget(key, secret, _company);

            var response = await http.SendAsync(() => new HttpRequestMessage(HttpMethod.Post, new Uri(BaseUrl + "v1/auth/login"))
            {
                Content = JsonContent.Create(new { api_key = key, api_secret = secret })
            }, ct);
            if (response.Result.IsFailure)
                return Result.Failure<string>(response.Status is HttpStatusCode.Unauthorized or HttpStatusCode.UnprocessableEntity
                    ? IntegrationErrors.VendorRejected
                    : response.Result.Error);

            var login = response.Result.Value.ValueKind == JsonValueKind.Object
                ? response.Result.Value.Deserialize<TecnofitLogin>(VendorHttp.Json)
                : null;
            if (login?.Token is not { Length: > 0 } token) return Result.Failure<string>(IntegrationErrors.VendorBadResponse);

            // Without a readable expiry, one hour; five minutes of margin in any case.
            var expires = DateTimeOffset.TryParse(login.ExpirationAt, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at)
                ? at
                : clock.GetUtcNow().AddHours(1);
            tokens.Set(key, secret, _company, token, expires - TimeSpan.FromMinutes(5));
            return Result.Success(token);
        }
    }
}
