using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using AzuliaWhiteLabel.Application.Integrations;
using AzuliaWhiteLabel.Domain.Common;
using AzuliaWhiteLabel.Domain.Integrations;
using Microsoft.Extensions.Logging;

namespace AzuliaWhiteLabel.Infrastructure.Integrations.NextFit;

/// <summary>
/// Next Fit connector (task 125), ported from the unmerged branch <c>feat/integracao-nextfit</c> of azulia-integracao-evo
/// (<c>ClienteNextFit</c>, <c>NextFitMapeador</c>). Registration only: the public API has no turnstile.
/// <list type="bullet">
///   <item><b>Auth:</b> the Api Key in <c>X-Api-Key</c>, no login. The key is only ever sent to https://*.nextfit.com.br:
///   the address is editable (the swagger publishes none), and a typo must not hand the academy's key to a third party.
///   The credential field refuses other hosts when saved; this connector checks again before every call.</item>
///   <item><b>Categories:</b> plans (<c>ContratoBase</c>), active and inactive: the student's contract has a modality
///   code, but no endpoint gives the modality name.</item>
///   <item><b>Students:</b> two listings, every person and every contract, with no request per student.</item>
///   <item><b>Guardian:</b> not read (owner's decision, 2026-12-02); the student gets the placeholder.</item>
/// </list>
/// </summary>
internal sealed class NextFitConnector(IHttpClientFactory httpClients, ILogger<NextFitConnector> logger, TimeProvider clock) : IVendorConnector
{
    public const string HttpClientName = "vendor-nextfit";

    /// <summary>Provisional (not published by Next Fit): the school may change it within nextfit.com.br.</summary>
    public const string DefaultBaseUrl = "https://api.nextfit.com.br";

    public const int PageSize = 100;

    /// <summary>2,000 pages of 100: contracts pile up history.</summary>
    internal const int MaxPages = 2000;

    /// <summary>Current contract statuses (allowlist). Suspenso is a leave; Agendado was bought and starts soon.</summary>
    internal static readonly HashSet<string> CurrentStatuses = new(StringComparer.Ordinal) { "ativo", "suspenso", "agendado" };

    private static readonly CredentialField BaseUrlField =
        VendorCatalog.Specs[IntegrationVendor.NextFit].Fields.Single(f => f.Key == "baseUrl");

    internal TimeSpan RetryWait { get; init; } = TimeSpan.FromSeconds(30);

    public IntegrationVendor Vendor => IntegrationVendor.NextFit;

    public async Task<Result<VendorAccountInfo>> TestAsync(VendorCredential credential, CancellationToken ct)
    {
        if (Client(credential) is not { } client) return Result.Failure<VendorAccountInfo>(IntegrationErrors.HostNotAllowed);
        // No total in the response: counting means reading.
        var people = await client.PagesAsync<NextFitPerson>("Pessoa/GetClientes?Inativo=false", ct);
        return people.IsFailure
            ? Result.Failure<VendorAccountInfo>(people.Error)
            : Result.Success(new VendorAccountInfo(people.Value.Count, false, null));
    }

    /// <summary>Active and inactive plans: a plan no longer sold is still the contract of whoever bought it.</summary>
    public async Task<Result<IReadOnlyList<VendorCategory>>> ListCategoriesAsync(VendorCredential credential, CancellationToken ct)
    {
        if (Client(credential) is not { } client) return Result.Failure<IReadOnlyList<VendorCategory>>(IntegrationErrors.HostNotAllowed);
        var active = await client.PagesAsync<NextFitPlan>("ContratoBase?Inativo=false", ct);
        if (active.IsFailure) return Result.Failure<IReadOnlyList<VendorCategory>>(active.Error);
        var inactive = await client.PagesAsync<NextFitPlan>("ContratoBase?Inativo=true", ct);
        if (inactive.IsFailure) return Result.Failure<IReadOnlyList<VendorCategory>>(inactive.Error);

        static IEnumerable<VendorCategory> Read(IEnumerable<NextFitPlan> plans, bool inactive) => plans
            .Where(p => p.Id is > 0)
            .Select(p => new VendorCategory(p.Id!.Value.ToString(CultureInfo.InvariantCulture),
                VendorText.Clean(p.Descricao) ?? $"Plano {p.Id.Value.ToString(CultureInfo.InvariantCulture)}", inactive));

        // Active wins: a plan listed in both is not inactive.
        return Result.Success<IReadOnlyList<VendorCategory>>(Read(active.Value, false).Concat(Read(inactive.Value, true))
            .DistinctBy(c => c.Code)
            .OrderBy(c => c.Inactive).ThenBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList());
    }

    public async Task<Result<IReadOnlyList<VendorStudent>>> ListStudentsAsync(
        VendorCredential credential, VendorListRequest request, CancellationToken ct)
    {
        var plans = request.Categories.Select(c => long.TryParse(c, out var id) ? id : 0).ToHashSet();
        if (plans.Count == 0 || plans.Contains(0)) return Result.Failure<IReadOnlyList<VendorStudent>>(IntegrationErrors.CategoryNotFound);
        if (Client(credential) is not { } client) return Result.Failure<IReadOnlyList<VendorStudent>>(IntegrationErrors.HostNotAllowed);

        var contracts = await client.PagesAsync<NextFitContract>("ContratoCliente", ct);
        if (contracts.IsFailure) return Result.Failure<IReadOnlyList<VendorStudent>>(contracts.Error);
        var people = await client.PagesAsync<NextFitPerson>("Pessoa/GetClientes", ct);
        if (people.IsFailure) return Result.Failure<IReadOnlyList<VendorStudent>>(people.Error);

        var byPerson = contracts.Value
            .Where(c => c.CodigoCliente is > 0 && c.CodigoContratoBase is { } plan && plans.Contains(plan))
            .GroupBy(c => c.CodigoCliente!.Value)
            .ToDictionary(g => g.Key, g => g.ToList());

        return Result.Success<IReadOnlyList<VendorStudent>>(people.Value
            .Where(p => p.Id is > 0 && byPerson.ContainsKey(p.Id.Value))
            .Select(p => ToStudent(p, byPerson[p.Id!.Value]))
            .OfType<VendorStudent>()
            .DistinctBy(s => s.ExternalPersonId)
            .ToList());
    }

    private NextFitClient? Client(VendorCredential credential)
    {
        var baseUrl = credential["baseUrl"] is { Length: > 0 } url ? url : DefaultBaseUrl;
        if (!BaseUrlField.Accepts(baseUrl)) return null;
        return new NextFitClient(
            new VendorHttp(httpClients.CreateClient(HttpClientName), "Next Fit", logger, clock) { RetryWait = RetryWait },
            new Uri(new Uri(baseUrl).GetLeftPart(UriPartial.Authority) + "/api/v1/"), credential["apiKey"]);
    }

    // ── Mapping (pure) ───────────────────────────────────────────────────────

    /// <param name="contracts">Only the person's contracts in the selected plans.</param>
    internal static VendorStudent? ToStudent(NextFitPerson person, IReadOnlyList<NextFitContract> contracts)
    {
        if (person.Id is not > 0 || string.IsNullOrWhiteSpace(person.Nome) || Choose(contracts) is not { } contract) return null;
        return new VendorStudent(
            person.Id.Value.ToString(CultureInfo.InvariantCulture), person.Nome.Trim(), VendorText.Date(person.DataNascimento),
            IsCurrent(contract), null, Phone(person.DddFone, person.Fone), VendorText.Clean(person.Email),
            VendorText.Gender(person.Sexo), VendorText.Date(contract.DataInicio));
    }

    /// <summary>The current contract that started last; without one, the latest.</summary>
    internal static NextFitContract? Choose(IReadOnlyList<NextFitContract> contracts) => contracts
        .OrderByDescending(IsCurrent)
        .ThenByDescending(c => VendorText.Date(c.DataInicio) ?? DateOnly.MinValue)
        .ThenByDescending(c => c.Id ?? 0)
        .FirstOrDefault();

    internal static bool IsCurrent(NextFitContract contract) => CurrentStatuses.Contains(VendorText.Normalize(contract.Status));

    /// <summary>Area code and number, digits only, 10 to 13 of them; otherwise none.</summary>
    internal static string? Phone(string? areaCode, string? number)
    {
        var digits = VendorText.Digits(number);
        if (digits.Length == 0) return null;
        var full = digits.Length >= 10 ? digits : VendorText.Digits(areaCode) + digits;
        return full.Length is >= 10 and <= 13 ? full : null;
    }

    private sealed class NextFitClient(VendorHttp http, Uri baseUri, string apiKey)
    {
        /// <summary>Skip/Take until <c>temProximaPagina = false</c> (or a short page); all or a failure (Lock A).</summary>
        public async Task<Result<List<T>>> PagesAsync<T>(string resource, CancellationToken ct)
        {
            var all = new List<T>();
            var separator = resource.Contains('?') ? '&' : '?';
            for (var page = 0; page < MaxPages; page++)
            {
                var response = await http.GetAsync(
                    new Uri(baseUri, $"{resource}{separator}Skip={(page * PageSize).ToString(CultureInfo.InvariantCulture)}&Take={PageSize}"),
                    m => m.Headers.Add("X-Api-Key", apiKey), ct);
                if (response.IsFailure) return Result.Failure<List<T>>(response.Error);
                var root = response.Value;
                if (root.ValueKind != JsonValueKind.Object) return Result.Failure<List<T>>(IntegrationErrors.VendorBadResponse);
                var items = VendorHttp.Items<T>(root.TryGetProperty("items", out var array) ? array : default);
                if (items.IsFailure) return items;
                all.AddRange(items.Value);
                var hasNext = root.TryGetProperty("temProximaPagina", out var next) && next.ValueKind is JsonValueKind.True or JsonValueKind.False
                    ? next.GetBoolean()
                    : items.Value.Count >= PageSize;
                if (!hasNext || items.Value.Count == 0) return Result.Success(all);
            }
            return Result.Failure<List<T>>(IntegrationErrors.VendorTooLarge);
        }
    }
}

// DTOs of the "Swagger API Pública Next Fit" (OpenAPI 3.0.1, v1), read on 2026-12-02 and never checked against a real
// account: all optional, texts raw, enums as text ("Ativo", "Cancelado").

internal sealed record NextFitPerson(
    long? Id,
    [property: JsonConverter(typeof(FlexibleTextConverter))] string? Nome,
    [property: JsonConverter(typeof(FlexibleTextConverter))] string? DataNascimento,
    [property: JsonConverter(typeof(FlexibleTextConverter))] string? Sexo,
    [property: JsonConverter(typeof(FlexibleTextConverter))] string? Email,
    [property: JsonConverter(typeof(FlexibleTextConverter))] string? DddFone,
    [property: JsonConverter(typeof(FlexibleTextConverter))] string? Fone);

internal sealed record NextFitPlan(long? Id, [property: JsonConverter(typeof(FlexibleTextConverter))] string? Descricao);

/// <summary>A student's contract in a plan. Status: Ativo, Cancelado, Encerrado, Suspenso, Bloqueado, Agendado, Erro.</summary>
internal sealed record NextFitContract(
    long? Id, long? CodigoCliente, long? CodigoContratoBase,
    [property: JsonConverter(typeof(FlexibleTextConverter))] string? DataInicio,
    [property: JsonConverter(typeof(FlexibleTextConverter))] string? Status);
