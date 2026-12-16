using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using AzuliaWhiteLabel.Application.Integrations;
using AzuliaWhiteLabel.Domain.Common;
using AzuliaWhiteLabel.Domain.Integrations;
using Microsoft.Extensions.Logging;

namespace AzuliaWhiteLabel.Infrastructure.Integrations.Evo;

/// <summary>
/// EVO (W12) connector (task 123), ported from azulia-integracao-evo (<c>ClienteEvo</c>, <c>EvoMapeador</c>).
/// <list type="bullet">
///   <item><b>Auth:</b> Basic, the academy's DNS as user and the secret key as password.</item>
///   <item><b>Categories:</b> activity groups (<c>/api/v1/activities</c>). A group becomes plans through
///   <c>/api/v3/membership?showActivitiesGroups=true</c>, read <i>without</i> <c>active=true</c>: a plan no longer sold
///   is still the current contract of whoever bought it.</item>
///   <item><b>Students:</b> <c>/api/v2/members?status=1</c> with memberships and guardians. The swimming contract
///   decides, not the member status: someone can be current in the gym and cancelled in swimming.</item>
///   <item><b>Quota:</b> the Plus plan has 100 requests a day. A daily run takes a handful (pages of 500); the budget per
///   run (<see cref="MaxRequestsPerRun"/>) keeps a loop gone wrong from eating the day.</item>
/// </list>
/// </summary>
internal sealed class EvoConnector(IHttpClientFactory httpClients, ILogger<EvoConnector> logger, TimeProvider clock) : IVendorConnector
{
    public const string HttpClientName = "vendor-evo";
    public const string BaseUrl = "https://evo-integracao-api.w12app.com.br/";
    public const int PageSize = 500;
    internal const int MaxPages = 100;
    internal const int MaxRequestsPerRun = 60;

    /// <summary>
    /// Contract situations that count as a current enrollment. <b>Allowlist</b>: the field is localized by the request
    /// culture, and an active student showing up as "ignored" in the preview (visible, fixable) beats an inactive one
    /// silently becoming a student.
    /// </summary>
    internal static readonly HashSet<string> ActiveSituations = new(StringComparer.Ordinal)
    {
        "active", "ativo", "ativa", "on vacation", "vacation", "ferias", "em ferias", "vip"
    };

    internal TimeSpan RetryWait { get; init; } = TimeSpan.FromSeconds(30);

    public IntegrationVendor Vendor => IntegrationVendor.Evo;

    public async Task<Result<VendorAccountInfo>> TestAsync(VendorCredential credential, CancellationToken ct)
    {
        var client = Client(credential);
        // One page only: EVO does not return totals, so the screen says "500+" when the page is full.
        var page = await client.ListAsync($"api/v2/members?status=1&take={PageSize}&skip=0", ct);
        if (page.IsFailure) return Result.Failure<VendorAccountInfo>(page.Error);
        // Usage is informative: an account without the endpoint still connects.
        var usage = await client.UsageAsync(ct);
        return Result.Success(new VendorAccountInfo(page.Value.Count, page.Value.Count >= PageSize, usage));
    }

    public async Task<Result<IReadOnlyList<VendorCategory>>> ListCategoriesAsync(VendorCredential credential, CancellationToken ct)
    {
        var activities = await Client(credential).PagesAsync<EvoActivity>((take, skip) => $"api/v1/activities?take={take}&skip={skip}", ct);
        if (activities.IsFailure) return Result.Failure<IReadOnlyList<VendorCategory>>(activities.Error);
        return Result.Success(Groups(activities.Value));
    }

    public async Task<Result<IReadOnlyList<VendorStudent>>> ListStudentsAsync(
        VendorCredential credential, VendorListRequest request, CancellationToken ct)
    {
        var groups = request.Categories.Select(c => long.TryParse(c, out var id) ? id : 0).ToHashSet();
        if (groups.Count == 0 || groups.Contains(0)) return Result.Failure<IReadOnlyList<VendorStudent>>(IntegrationErrors.CategoryNotFound);

        var client = Client(credential);
        var plans = await client.PagesAsync<EvoPlan>(
            (take, skip) => $"api/v3/membership?showActivitiesGroups=true&take={take}&skip={skip}", ct);
        if (plans.IsFailure) return Result.Failure<IReadOnlyList<VendorStudent>>(plans.Error);
        var inScope = PlansOfGroups(plans.Value, groups);
        if (inScope.Count == 0) return Result.Failure<IReadOnlyList<VendorStudent>>(IntegrationErrors.CategoryNotFound);

        var members = await client.PagesAsync<EvoMember>(
            (take, skip) => $"api/v2/members?showMemberships=true&showsResponsibles=true&status=1&take={take}&skip={skip}", ct);
        if (members.IsFailure) return Result.Failure<IReadOnlyList<VendorStudent>>(members.Error);

        return Result.Success<IReadOnlyList<VendorStudent>>(members.Value
            .Select(m => ToStudent(m, inScope)).OfType<VendorStudent>().DistinctBy(s => s.ExternalPersonId).ToList());
    }

    private EvoClient Client(VendorCredential credential) => new(
        new VendorHttp(httpClients.CreateClient(HttpClientName), "EVO", logger, clock) { RetryWait = RetryWait, MaxRequests = MaxRequestsPerRun },
        credential);

    // ── Mapping (pure) ───────────────────────────────────────────────────────

    internal static IReadOnlyList<VendorCategory> Groups(IEnumerable<EvoActivity> activities) => activities
        .Where(a => a.IdActivityGroup is > 0 && !string.IsNullOrWhiteSpace(a.ActivityGroup))
        .GroupBy(a => a.IdActivityGroup!.Value)
        .Select(g => new VendorCategory(g.Key.ToString(CultureInfo.InvariantCulture), g.First().ActivityGroup!.Trim(),
            g.All(a => a.Inactive == true)))
        .OrderBy(c => c.Inactive).ThenBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase)
        .ToList();

    /// <summary>"The school picked these activity groups" → "these plans": the plans that release any of them.</summary>
    internal static HashSet<long> PlansOfGroups(IEnumerable<EvoPlan> plans, IReadOnlySet<long> groups) => plans
        .Where(p => p.IdMembership is > 0 && p.ActivitiesGroups is not null
            && p.ActivitiesGroups.Any(g => g.IdGroupActivity is { } id && groups.Contains(id)))
        .Select(p => p.IdMembership!.Value)
        .ToHashSet();

    /// <summary>A member with a contract in scope, or null. The person (<c>idMember</c>) is the identity, never the contract.</summary>
    internal static VendorStudent? ToStudent(EvoMember member, IReadOnlySet<long> plans)
    {
        if (member.IdMember is not > 0) return null;
        var contract = ContractInScope(member, plans);
        if (contract is null) return null;
        var name = string.Join(' ', new[] { member.FirstName, member.LastName }.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p!.Trim()));
        if (name.Length == 0) name = member.RegisterName?.Trim() ?? "";
        if (name.Length == 0) return null;

        var guardian = member.Responsibles?.FirstOrDefault(r => !string.IsNullOrWhiteSpace(r.Name));
        return new VendorStudent(
            member.IdMember.Value.ToString(CultureInfo.InvariantCulture), name, VendorText.Date(member.BirthDate), IsCurrent(contract),
            VendorText.Clean(guardian?.Name), Phone(member), Email(member), VendorText.Gender(member.Gender),
            VendorText.Date(contract.StartDate));
    }

    /// <summary>The swimming contract; a current one wins over an ended one.</summary>
    private static EvoMemberContract? ContractInScope(EvoMember member, IReadOnlySet<long> plans)
    {
        EvoMemberContract? found = null;
        foreach (var contract in member.Memberships ?? [])
        {
            if (contract.IdMembership is not { } id || !plans.Contains(id)) continue;
            if (IsCurrent(contract)) return contract;
            found ??= contract;
        }
        return found;
    }

    private static bool IsCurrent(EvoMemberContract contract)
        => string.IsNullOrWhiteSpace(contract.CancelDate) && ActiveSituations.Contains(VendorText.Normalize(contract.MembershipStatus));

    /// <summary>The guardian's first: for children the useful phone is the adult's.</summary>
    private static string? Phone(EvoMember member)
        => (member.Responsibles ?? []).Select(r => VendorText.Clean(r.Cellphone) ?? VendorText.Clean(r.Phone)).FirstOrDefault(p => p is not null)
           ?? (member.Contacts ?? []).Select(c => VendorText.Clean(c.Phone)).FirstOrDefault(p => p is not null);

    private static string? Email(EvoMember member)
        => (member.Responsibles ?? []).Select(r => VendorText.Clean(r.Email)).FirstOrDefault(e => e is not null)
           ?? VendorText.Clean(member.Email);

    /// <summary>HTTP of one run, with the school's credential.</summary>
    private sealed class EvoClient(VendorHttp http, VendorCredential credential)
    {
        private readonly string _branch = long.TryParse(credential["branchId"], out var branch) && branch > 0
            ? "&idBranch=" + branch.ToString(CultureInfo.InvariantCulture)
            : "";

        private readonly AuthenticationHeaderValue _basic = new("Basic",
            Convert.ToBase64String(Encoding.UTF8.GetBytes($"{credential["dns"]}:{credential["secretKey"]}")));

        /// <summary>A GET that returns a list: a bare array or an object with the list inside.</summary>
        public async Task<Result<List<JsonElement>>> ListAsync(string route, CancellationToken ct)
        {
            var response = await http.GetAsync(new Uri(BaseUrl + route + _branch), m => m.Headers.Authorization = _basic, ct);
            if (response.IsFailure) return Result.Failure<List<JsonElement>>(response.Error);
            var root = response.Value;
            if (root.ValueKind == JsonValueKind.Object)
                foreach (var name in new[] { "list", "data", "items", "content", "result", "results" })
                    if (root.TryGetProperty(name, out var inner) && inner.ValueKind == JsonValueKind.Array)
                    {
                        root = inner;
                        break;
                    }
            if (root.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined) return Result.Success(new List<JsonElement>());
            return root.ValueKind == JsonValueKind.Array
                ? Result.Success(root.EnumerateArray().Select(e => e.Clone()).ToList())
                : Result.Failure<List<JsonElement>>(IntegrationErrors.VendorBadResponse);
        }

        /// <summary>Every page or a failure: hitting the page cap is a failure too (the rest would be left out).</summary>
        public async Task<Result<List<T>>> PagesAsync<T>(Func<int, int, string> route, CancellationToken ct)
        {
            var all = new List<T>();
            for (var page = 0; page < MaxPages; page++)
            {
                var items = await ListAsync(route(PageSize, page * PageSize), ct);
                if (items.IsFailure) return Result.Failure<List<T>>(items.Error);
                var typed = VendorHttp.Items<T>(JsonSerializer.SerializeToElement(items.Value));
                if (typed.IsFailure) return typed;
                all.AddRange(typed.Value);
                if (items.Value.Count < PageSize) return Result.Success(all);
            }
            return Result.Failure<List<T>>(IntegrationErrors.VendorTooLarge);
        }

        public async Task<int?> UsageAsync(CancellationToken ct)
        {
            var response = await http.GetAsync(new Uri(BaseUrl + "api/v1/configuration/api-usage"), m => m.Headers.Authorization = _basic, ct);
            if (response.IsFailure) return null;
            var root = response.Value.ValueKind == JsonValueKind.Array ? response.Value.EnumerateArray().LastOrDefault() : response.Value;
            if (root.ValueKind != JsonValueKind.Object) return null;
            foreach (var property in root.EnumerateObject())
                if (property.Name is "totalHits" or "hits" or "requests" or "total" && property.Value.TryGetInt32(out var hits))
                    return hits;
            return null;
        }
    }
}
