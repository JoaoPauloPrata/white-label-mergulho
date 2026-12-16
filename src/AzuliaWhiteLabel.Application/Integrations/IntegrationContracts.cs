using AzuliaWhiteLabel.Domain.Common;
using AzuliaWhiteLabel.Domain.Integrations;

namespace AzuliaWhiteLabel.Application.Integrations;

/// <summary>Credential of one school in one vendor: field key → value (keys from <see cref="VendorCatalog"/>).</summary>
public sealed class VendorCredential(IReadOnlyDictionary<string, string> fields)
{
    public IReadOnlyDictionary<string, string> Fields { get; } = fields;

    public string this[string key] => Fields.TryGetValue(key, out var value) ? value : "";
}

/// <summary>A modality or plan of the vendor, as the school picks it (the allowlist of who is a student).</summary>
/// <param name="Inactive">No longer sold; still the current contract of whoever bought it, so it stays pickable.</param>
public sealed record VendorCategory(string Code, string Name, bool Inactive);

/// <summary>How far a long listing is (Tecnofit reads one contract list per person).</summary>
public sealed record VendorProgress(int Done, int Total);

/// <param name="Categories">Codes from <see cref="IVendorConnector.ListCategoriesAsync"/>; never empty.</param>
/// <param name="KnownPersonIds">Normalized ids of the people already linked: a connector may report them as inactive
/// without an extra call when the vendor already says they have no contract at all.</param>
public sealed record VendorListRequest(
    IReadOnlyList<string> Categories, IReadOnlySet<string> KnownPersonIds, IProgress<VendorProgress>? Progress = null);

/// <summary>What a connection test found. Null fields: the vendor does not tell.</summary>
/// <param name="ActiveStudentsCapped">The count stopped at one page; the real number is at least this.</param>
/// <param name="RequestsThisMonth">API usage of the account this month, when the vendor reports it (EVO).</param>
public sealed record VendorAccountInfo(int? ActiveStudents, bool ActiveStudentsCapped, int? RequestsThisMonth);

/// <summary>
/// Connector of one vendor (tasks 122–125). Reading is all-or-nothing (Lock A): a failed page, a refused quota or an
/// expired credential is a failure of the whole list, never a shorter list. Failures are <see cref="IntegrationErrors"/>
/// of the vendor family (VendorRejected, VendorRateLimited...), never vendor text: the response body may echo personal data.
/// </summary>
public interface IVendorConnector
{
    IntegrationVendor Vendor { get; }

    Task<Result<VendorAccountInfo>> TestAsync(VendorCredential credential, CancellationToken ct);

    /// <summary>The modalities/plans the school picks from (the codes stored in the integration's categories).</summary>
    Task<Result<IReadOnlyList<VendorCategory>>> ListCategoriesAsync(VendorCredential credential, CancellationToken ct);

    /// <summary>
    /// Everyone with a contract in one of the categories, current or not (<c>Active</c> tells which). People outside
    /// the categories are left out: for the planner they are absent.
    /// </summary>
    Task<Result<IReadOnlyList<VendorStudent>>> ListStudentsAsync(
        VendorCredential credential, VendorListRequest request, CancellationToken ct);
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
/// <param name="Kind">text, number or url.</param>
/// <param name="HostSuffix">For url fields: the only domain (and its subdomains) the credential may be sent to.</param>
public sealed record CredentialField(string Key, bool Secret, bool Required, string Kind, string? HostSuffix = null)
{
    /// <summary>https, the allowed domain, no user info, port, path or query: a typo never ships the key elsewhere.</summary>
    public bool Accepts(string value)
    {
        if (Kind == "number") return long.TryParse(value, out var n) && n > 0;
        if (Kind != "url") return true;
        return Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps
            && string.IsNullOrEmpty(uri.UserInfo) && uri.IsDefaultPort && uri.AbsolutePath is "" or "/" && uri.Query.Length == 0
            && HostSuffix is not null
            && (uri.Host.Equals(HostSuffix, StringComparison.OrdinalIgnoreCase)
                || uri.Host.EndsWith("." + HostSuffix, StringComparison.OrdinalIgnoreCase));
    }
}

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
            // Basic auth: the school's DNS as user and the secret key as password; the branch for multi-unit accounts.
            [IntegrationVendor.Evo] = (true, [new("dns", false, true, "text"), new("secretKey", true, true, "text"),
                new("branchId", false, false, "number")]),
            // Login with API_KEY + API_SECRET (Gerencial → API ABERTA); the unit only for multi-company accounts.
            [IntegrationVendor.Tecnofit] = (true, [new("apiKey", true, true, "text"), new("apiSecret", true, true, "text"),
                new("companyId", false, false, "number")]),
            // X-Api-Key header; the public API has no turnstile accesses. The address is not published by Next Fit: it
            // can be changed, but only to a nextfit.com.br host, so the key never leaves the vendor.
            [IntegrationVendor.NextFit] = (false, [new("apiKey", true, true, "text"),
                new("baseUrl", false, false, "url", "nextfit.com.br")]),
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

/// <param name="Message">For failed runs, the error code (Integration.Vendor*); for blocked runs, a description.</param>
public sealed record IntegrationRunDto(
    Guid Id, string Trigger, string Status, int Listed, int Created, int Deactivated, int Linked, int Unchanged, int Ignored,
    string? Message, DateTimeOffset StartedAt);

/// <summary>State of the school's integration. Secret fields of the credential are never part of it.</summary>
public sealed record SchoolIntegrationDto(
    string? Vendor, string? Status, string? PausedReason, bool HasCredential, DateTimeOffset? CredentialUpdatedAt,
    IReadOnlyDictionary<string, string> PublicFields, IntegrationSettingsDto Settings, bool ConnectorAvailable,
    IReadOnlyList<IntegrationRunDto> Runs);

public sealed record PlanItemDto(string Name, string? Reason);

/// <summary>Result of a run: the buckets with names (preview) or what was applied.</summary>
/// <param name="Status">previewed, applied, failed (vendor not read completely) or blocked (deactivation limit).</param>
/// <param name="ErrorCode">For failed runs: why the vendor could not be read (Integration.*).</param>
public sealed record ReconciliationResultDto(
    string Status, int Listed, int ManagedActive, int LimitPct,
    IReadOnlyList<PlanItemDto> Create, IReadOnlyList<PlanItemDto> Deactivate, IReadOnlyList<PlanItemDto> Ignored,
    int Unchanged, int Linked, string? ErrorCode = null);

/// <summary>A run that goes on in the background (a Tecnofit listing takes minutes).</summary>
/// <param name="Status">running, or the final status of the run (previewed, applied, failed, blocked), or error.</param>
/// <param name="ErrorCode">For failed runs and errors: why (Integration.*).</param>
public sealed record IntegrationRunStateDto(
    Guid Id, string Trigger, string Status, VendorProgress? Progress, ReconciliationResultDto? Result, string? ErrorCode);

/// <summary>Runs of the integration in the background, one at a time per school (task 124).</summary>
public interface IIntegrationRuns
{
    /// <summary>Starts a run of the school and returns at once. Fails when the school already has one going.</summary>
    Result<Guid> Start(Guid tenantId, Guid schoolId, string trigger);

    /// <summary>A run started by this API instance, of that tenant and school. Kept for a few hours.</summary>
    IntegrationRunStateDto? Find(Guid tenantId, Guid schoolId, Guid runId);

    /// <summary>Runs now and waits (the daily job). Skips the school when a run of it is already going.</summary>
    Task<string> RunAsync(Guid tenantId, Guid schoolId, string trigger, CancellationToken ct);
}
