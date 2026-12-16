using AzuliaWhiteLabel.Domain.Common;

namespace AzuliaWhiteLabel.Domain.Integrations;

/// <summary>Management systems a school can connect (task 120). The value is the code stored in the database.</summary>
public enum IntegrationVendor
{
    Pacto,
    Evo,
    Tecnofit,
    NextFit
}

public enum IntegrationStatus
{
    Active,
    Paused
}

public static class IntegrationErrors
{
    public static readonly Error NotConfigured = Error.NotFound("Integration.NotConfigured");
    public static readonly Error VendorInvalid = Error.Validation("Integration.VendorInvalid");
    public static readonly Error VendorChangeBlocked = Error.BusinessRule("Integration.VendorChangeBlocked");
    public static readonly Error CredentialFieldMissing = Error.Validation("Integration.CredentialFieldMissing");
    public static readonly Error CredentialMissing = Error.BusinessRule("Integration.CredentialMissing");
    public static readonly Error CredentialKeyMissing = Error.BusinessRule("Integration.CredentialKeyMissing");
    public static readonly Error ConnectorUnavailable = Error.BusinessRule("Integration.ConnectorUnavailable");
    public static readonly Error MaxAgeInvalid = Error.Validation("Integration.MaxAgeInvalid");
    public static readonly Error LimitInvalid = Error.Validation("Integration.LimitInvalid");
    public static readonly Error CategoriesInvalid = Error.Validation("Integration.CategoriesInvalid");
    public static readonly Error Paused = Error.BusinessRule("Integration.Paused");
    public static readonly Error NotPaused = Error.BusinessRule("Integration.NotPaused");

    /// <summary>The vendor could not be read completely (network, timeout, outage): nothing was applied.</summary>
    public static readonly Error VendorUnavailable = Error.BusinessRule("Integration.VendorUnavailable");

    // Why a vendor call failed (tasks 122–125). Each one is also the message of a failed run.
    public static readonly Error VendorRejected = Error.BusinessRule("Integration.VendorRejected");
    public static readonly Error VendorForbidden = Error.BusinessRule("Integration.VendorForbidden");
    public static readonly Error VendorRateLimited = Error.BusinessRule("Integration.VendorRateLimited");
    public static readonly Error VendorNotFound = Error.BusinessRule("Integration.VendorNotFound");
    public static readonly Error VendorRequestRejected = Error.BusinessRule("Integration.VendorRequestRejected");
    public static readonly Error VendorBadResponse = Error.BusinessRule("Integration.VendorBadResponse");
    public static readonly Error VendorTooLarge = Error.BusinessRule("Integration.VendorTooLarge");
    public static readonly Error HostNotAllowed = Error.Validation("Integration.HostNotAllowed");
    public static readonly Error CategoriesRequired = Error.BusinessRule("Integration.CategoriesRequired");
    public static readonly Error CategoryNotFound = Error.BusinessRule("Integration.CategoryNotFound");

    /// <summary>Nobody in the selected categories: read as a misconfiguration, never as "everybody left".</summary>
    public static readonly Error EmptyScope = Error.BusinessRule("Integration.EmptyScope");

    public static readonly Error RunInProgress = Error.Conflict("Integration.RunInProgress");
    public static readonly Error RunNotFound = Error.NotFound("Integration.RunNotFound");
}

/// <summary>
/// Integration of one school with one vendor (tasks 120, 121). The credential itself is opaque here: the domain only
/// knows whether one is stored. Pausing stops every scheduled run until a person resumes it.
/// </summary>
public sealed class SchoolIntegration
{
    public const int MaxCategories = 100;

    private readonly List<string> _categories = [];

    private SchoolIntegration() { }

    public Guid TenantId { get; private set; }
    public Guid SchoolId { get; private set; }
    public IntegrationVendor Vendor { get; private set; }
    public IntegrationStatus Status { get; private set; }
    public string? PausedReason { get; private set; }
    public bool OverrideLimitOnce { get; private set; }
    public bool ReconciliationEnabled { get; private set; }
    public int? MaxAge { get; private set; }
    public int DeactivationLimitPct { get; private set; }
    public IReadOnlyList<string> Categories => _categories.AsReadOnly();
    public DateTimeOffset? CredentialUpdatedAt { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public bool HasCredential => CredentialUpdatedAt is not null;

    public static SchoolIntegration Create(Guid tenantId, Guid schoolId, IntegrationVendor vendor, DateTimeOffset now) => new()
    {
        TenantId = tenantId, SchoolId = schoolId, Vendor = vendor, Status = IntegrationStatus.Active,
        DeactivationLimitPct = 10, CreatedAt = now, UpdatedAt = now
    };

    public static SchoolIntegration Restore(Guid tenantId, Guid schoolId, IntegrationVendor vendor, IntegrationStatus status,
        string? pausedReason, bool overrideLimitOnce, bool reconciliationEnabled, int? maxAge, int deactivationLimitPct,
        IEnumerable<string> categories, DateTimeOffset? credentialUpdatedAt, DateTimeOffset createdAt, DateTimeOffset updatedAt)
    {
        var integration = new SchoolIntegration
        {
            TenantId = tenantId, SchoolId = schoolId, Vendor = vendor, Status = status, PausedReason = pausedReason,
            OverrideLimitOnce = overrideLimitOnce, ReconciliationEnabled = reconciliationEnabled, MaxAge = maxAge,
            DeactivationLimitPct = deactivationLimitPct, CredentialUpdatedAt = credentialUpdatedAt, CreatedAt = createdAt,
            UpdatedAt = updatedAt
        };
        integration._categories.AddRange(categories);
        return integration;
    }

    /// <summary>
    /// Another vendor means other credentials and other filters, so both are cleared. Blocked while the school has
    /// students linked to the current vendor: the person disconnects first, on purpose.
    /// </summary>
    public Result ChangeVendor(IntegrationVendor vendor, bool hasLinkedStudents, DateTimeOffset now)
    {
        if (vendor == Vendor) return Result.Success();
        if (hasLinkedStudents) return Result.Failure(IntegrationErrors.VendorChangeBlocked);

        Vendor = vendor;
        CredentialUpdatedAt = null;
        ReconciliationEnabled = false;
        _categories.Clear();
        UpdatedAt = now;
        return Result.Success();
    }

    public void CredentialSaved(DateTimeOffset now)
    {
        CredentialUpdatedAt = now;
        UpdatedAt = now;
    }

    public Result UpdateSettings(bool reconciliationEnabled, int? maxAge, int deactivationLimitPct,
        IReadOnlyList<string> categories, DateTimeOffset now)
    {
        if (maxAge is < 1 or > 120) return Result.Failure(IntegrationErrors.MaxAgeInvalid);
        if (deactivationLimitPct is < 1 or > 100) return Result.Failure(IntegrationErrors.LimitInvalid);
        var cleaned = categories.Select(c => c?.Trim() ?? "").Where(c => c.Length > 0).Distinct().ToList();
        if (cleaned.Count > MaxCategories || cleaned.Any(c => c.Length > 120)) return Result.Failure(IntegrationErrors.CategoriesInvalid);
        if (reconciliationEnabled && !HasCredential) return Result.Failure(IntegrationErrors.CredentialMissing);

        ReconciliationEnabled = reconciliationEnabled;
        MaxAge = maxAge;
        DeactivationLimitPct = deactivationLimitPct;
        _categories.Clear();
        _categories.AddRange(cleaned);
        UpdatedAt = now;
        return Result.Success();
    }

    /// <summary>Stops the scheduled runs; <paramref name="reason"/> is shown to the school (no personal data).</summary>
    public void Pause(string reason, DateTimeOffset now)
    {
        Status = IntegrationStatus.Paused;
        PausedReason = reason.Length > 500 ? reason[..500] : reason;
        OverrideLimitOnce = false;
        UpdatedAt = now;
    }

    /// <summary>A person looked at the blocked run and agreed: the next run applies even above the limit.</summary>
    public Result Resume(DateTimeOffset now)
    {
        if (Status != IntegrationStatus.Paused) return Result.Failure(IntegrationErrors.NotPaused);
        Status = IntegrationStatus.Active;
        PausedReason = null;
        OverrideLimitOnce = true;
        UpdatedAt = now;
        return Result.Success();
    }

    public void LimitOverrideUsed(DateTimeOffset now)
    {
        OverrideLimitOnce = false;
        UpdatedAt = now;
    }
}
