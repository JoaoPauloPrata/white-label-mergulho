namespace AzuliaWhiteLabel.Domain.Tenants;

/// <summary>
/// A host of a <see cref="Tenant"/>: a platform subdomain (serving as soon as it is registered) or the client's own
/// domain (task 014), which is verified once its DNS points to the platform and the certificate can be issued.
/// </summary>
public sealed class TenantHost
{
    private TenantHost(HostName name, bool isCustom, DateTimeOffset? verifiedAt)
    {
        Name = name;
        IsCustom = isCustom;
        VerifiedAt = verifiedAt;
    }

    public HostName Name { get; }

    /// <summary>The client's own domain (registered at the hosting provider), not a platform subdomain.</summary>
    public bool IsCustom { get; }

    /// <summary>When the host started serving: creation for platform subdomains, the DNS check for custom domains.</summary>
    public DateTimeOffset? VerifiedAt { get; private set; }

    public bool IsVerified => VerifiedAt is not null;

    internal static TenantHost Platform(HostName name, DateTimeOffset now) => new(name, isCustom: false, now);

    internal static TenantHost Custom(HostName name) => new(name, isCustom: true, verifiedAt: null);

    // Persistence only: rebuilds the host from stored state.
    public static TenantHost Restore(HostName name, bool isCustom, DateTimeOffset? verifiedAt) => new(name, isCustom, verifiedAt);

    internal bool MarkVerified(DateTimeOffset now)
    {
        if (IsVerified) return false;
        VerifiedAt = now;
        return true;
    }
}
