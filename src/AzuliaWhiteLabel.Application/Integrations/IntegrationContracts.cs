using AzuliaWhiteLabel.Domain.Common;
using AzuliaWhiteLabel.Domain.Integrations;

namespace AzuliaWhiteLabel.Application.Integrations;

/// <summary>Credential of one school in one vendor: field key → value (keys from <see cref="VendorCatalog"/>).</summary>
public sealed class VendorCredential(IReadOnlyDictionary<string, string> fields)
{
    public IReadOnlyDictionary<string, string> Fields { get; } = fields;

    public string this[string key] => Fields.TryGetValue(key, out var value) ? value : "";
}

/// <summary>
/// Connector of one vendor (tasks 122–125). Reading is all-or-nothing (Lock A): a failed page, a refused quota or an
/// expired credential is a failure of the whole list, never a shorter list.
/// </summary>
public interface IVendorConnector
{
    IntegrationVendor Vendor { get; }

    Task<Result> TestAsync(VendorCredential credential, CancellationToken ct);

    /// <param name="categories">Modalities/plans of the school (allowlist); the connector sets <c>Active</c> with them.</param>
    Task<Result<IReadOnlyList<VendorStudent>>> ListStudentsAsync(
        VendorCredential credential, IReadOnlyList<string> categories, CancellationToken ct);
}

public interface IVendorConnectors
{
    IVendorConnector? Find(IntegrationVendor vendor);
}

/// <summary>Encrypts credentials bound to their school and vendor; the key never lives in the database.</summary>
public interface ICredentialProtector
{
    bool IsConfigured { get; }

    byte[] Protect(VendorCredential credential, Guid tenantId, Guid schoolId, IntegrationVendor vendor);

    VendorCredential Unprotect(byte[] protectedData, Guid tenantId, Guid schoolId, IntegrationVendor vendor);
}

/// <summary>Integration of a school of the request tenant.</summary>
public interface ISchoolIntegrationRepository
{
    Task<SchoolIntegration?> GetAsync(Guid schoolId, CancellationToken ct);

    /// <summary>Upsert. Without a credential date (vendor changed) the stored credential is dropped too.</summary>
    Task SaveAsync(SchoolIntegration integration, CancellationToken ct);

    Task DeleteAsync(Guid schoolId, CancellationToken ct);

    /// <param name="publicFields">Non-secret fields (unit code, DNS) the screen may show again.</param>
    Task SaveCredentialAsync(Guid schoolId, byte[] protectedData, IReadOnlyDictionary<string, string> publicFields, CancellationToken ct);

    Task<byte[]?> GetCredentialAsync(Guid schoolId, CancellationToken ct);

    Task<IReadOnlyDictionary<string, string>> GetPublicFieldsAsync(Guid schoolId, CancellationToken ct);

    Task<bool> HasLinksAsync(Guid schoolId, IntegrationVendor vendor, CancellationToken ct);
}

public sealed record IntegrationRun(
    Guid Id, Guid SchoolId, IntegrationVendor Vendor, string Trigger, string Status, int Listed, int Created,
    int Deactivated, int Linked, int Unchanged, int Ignored, string? Message, DateTimeOffset StartedAt, DateTimeOffset FinishedAt);

/// <summary>Students, links and runs of a school of the request tenant, for the reconciliation.</summary>
public interface IReconciliationStore
{
    Task<IReadOnlyList<LocalStudent>> StudentsAsync(Guid schoolId, CancellationToken ct);

    /// <summary>Links of the vendor, keyed by the normalized external person id.</summary>
    Task<IReadOnlyDictionary<string, Guid>> LinksAsync(Guid schoolId, IntegrationVendor vendor, CancellationToken ct);

    Task<Guid?> HoldingClassAsync(Guid schoolId, string holdingKind, CancellationToken ct);

    /// <summary>New students, their enrollment in the waiting class and their links, in bulk.</summary>
    Task CreateAsync(Guid schoolId, IntegrationVendor vendor, IReadOnlyList<(Domain.Students.Student Student, string ExternalPersonId)> students,
        Guid waitingClassId, DateTimeOffset now, CancellationToken ct);

    Task LinkAsync(Guid schoolId, IntegrationVendor vendor, IReadOnlyList<LinkToCreate> links, DateTimeOffset now, CancellationToken ct);

    Task<int> DeactivateAsync(Guid schoolId, IReadOnlyList<Guid> studentIds, Guid? inactiveClassId, DateTimeOffset now, CancellationToken ct);

    Task AddRunAsync(IntegrationRun run, CancellationToken ct);

    Task<IReadOnlyList<IntegrationRun>> RecentRunsAsync(Guid schoolId, int limit, CancellationToken ct);
}

/// <summary>Schools of every tenant whose daily reconciliation is on (cross-tenant, for the scheduled job only).</summary>
public interface IReconciliationSchedule
{
    Task<IReadOnlyList<(Guid TenantId, Guid SchoolId)>> DueAsync(CancellationToken ct);
}

/// <param name="Secret">Secret fields are write-only: never returned, kept when sent empty.</param>
public sealed record CredentialField(string Key, bool Secret, bool Required, string Kind);

/// <param name="ConnectorAvailable">False while the vendor's connector is not built yet (tasks 122–125).</param>
public sealed record VendorDto(string Code, bool ConnectorAvailable, bool HasTurnstile, IReadOnlyList<CredentialField> Fields);

/// <summary>Vendors and the fields of their credentials (how each one authenticates belongs to the connector).</summary>
public static class VendorCatalog
{
    public static readonly IReadOnlyDictionary<IntegrationVendor, (bool HasTurnstile, CredentialField[] Fields)> Specs =
        new Dictionary<IntegrationVendor, (bool, CredentialField[])>
        {
            // Bearer with the school's secret key; the unit is the "empresa" code in Pacto.
            [IntegrationVendor.Pacto] = (true, [new("companyId", false, true, "number"), new("secretKey", true, true, "text")]),
            // Basic auth: the school's DNS as user and the secret key as password.
            [IntegrationVendor.Evo] = (true, [new("dns", false, true, "text"), new("secretKey", true, true, "text")]),
            // Login with API_KEY + API_SECRET (Gerencial → API ABERTA); the unit only for multi-company accounts.
            [IntegrationVendor.Tecnofit] = (true, [new("apiKey", true, true, "text"), new("apiSecret", true, true, "text"),
                new("companyId", false, false, "number")]),
            // X-Api-Key header; the public API has no turnstile accesses.
            [IntegrationVendor.NextFit] = (false, [new("apiKey", true, true, "text")]),
        };

    public static string Code(IntegrationVendor vendor) => vendor switch
    {
        IntegrationVendor.Pacto => "pacto",
        IntegrationVendor.Evo => "evo",
        IntegrationVendor.Tecnofit => "tecnofit",
        IntegrationVendor.NextFit => "nextFit",
        _ => throw new ArgumentOutOfRangeException(nameof(vendor))
    };

    public static IntegrationVendor? Parse(string? code)
        => Enum.GetValues<IntegrationVendor>().Where(v => Code(v) == code).Select(v => (IntegrationVendor?)v).FirstOrDefault();
}

public sealed record IntegrationSettingsDto(bool ReconciliationEnabled, int? MaxAge, int DeactivationLimitPct, IReadOnlyList<string> Categories);

public sealed record IntegrationRunDto(
    Guid Id, string Trigger, string Status, int Listed, int Created, int Deactivated, int Linked, int Unchanged, int Ignored,
    DateTimeOffset StartedAt);

/// <summary>State of the school's integration. Secret fields of the credential are never part of it.</summary>
public sealed record SchoolIntegrationDto(
    string? Vendor, string? Status, string? PausedReason, bool HasCredential, DateTimeOffset? CredentialUpdatedAt,
    IReadOnlyDictionary<string, string> PublicFields, IntegrationSettingsDto Settings, bool ConnectorAvailable,
    IReadOnlyList<IntegrationRunDto> Runs);

public sealed record PlanItemDto(string Name, string? Reason);

/// <summary>Result of a run: the buckets with names (preview) or what was applied.</summary>
/// <param name="Status">previewed, applied, failed (vendor not read completely) or blocked (deactivation limit).</param>
public sealed record ReconciliationResultDto(
    string Status, int Listed, int ManagedActive, int LimitPct,
    IReadOnlyList<PlanItemDto> Create, IReadOnlyList<PlanItemDto> Deactivate, IReadOnlyList<PlanItemDto> Ignored,
    int Unchanged, int Linked);
