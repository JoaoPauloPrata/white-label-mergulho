using System.Text.RegularExpressions;
using AzuliaWhiteLabel.Domain.Common;

namespace AzuliaWhiteLabel.Domain.Tenants;

/// <summary>
/// A white-label client. Requests are matched to a tenant by host; a suspended tenant is blocked.
/// </summary>
public sealed partial class Tenant : Entity
{
    private const int MaxNameLength = 200;

    /// <summary>Slug of the tenant the platform operator works from: it keeps the default theme of the product.</summary>
    public const string PlatformOperatorSlug = "plataforma";

    private readonly List<TenantHost> _hosts = [];

    private Tenant() { }

    public string Name { get; private set; } = null!;

    /// <summary>Stable technical identifier (e.g. storage prefixes, platform subdomain).</summary>
    public string Slug { get; private set; } = null!;

    /// <summary>The platform operator's own tenant, which has no brand of its own to customize.</summary>
    public bool IsPlatformOperator => Slug == PlatformOperatorSlug;

    public TenantStatus Status { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public IReadOnlyList<HostName> Hosts => _hosts.Select(h => h.Name).ToList();

    /// <summary>Every host with its kind and verification (task 014).</summary>
    public IReadOnlyList<TenantHost> HostEntries => _hosts.AsReadOnly();

    /// <summary>Canonical address of the client: requests on its other hosts are redirected here.</summary>
    public HostName PrimaryHost { get; private set; } = null!;

    public static Result<Tenant> Create(string name, string slug, string host, DateTimeOffset now)
    {
        var trimmedName = name?.Trim() ?? string.Empty;
        if (trimmedName.Length is 0 or > MaxNameLength)
            return Result.Failure<Tenant>(TenantErrors.NameInvalid);

        if (slug is null || !SlugPattern().IsMatch(slug))
            return Result.Failure<Tenant>(TenantErrors.SlugInvalid);

        var hostName = HostName.Create(host);
        if (hostName.IsFailure)
            return Result.Failure<Tenant>(hostName.Error);

        var tenant = new Tenant
        {
            Id = Guid.CreateVersion7(),
            Name = trimmedName,
            Slug = slug,
            Status = TenantStatus.Active,
            CreatedAt = now,
            UpdatedAt = now,
            PrimaryHost = hostName.Value
        };
        tenant._hosts.Add(TenantHost.Platform(hostName.Value, now));

        return Result.Success(tenant);
    }

    // Persistence only: rebuilds the aggregate from stored state without re-running invariants.
    public static Tenant Restore(Guid id, string name, string slug, TenantStatus status,
        DateTimeOffset createdAt, DateTimeOffset updatedAt, IEnumerable<TenantHost> hosts, HostName primaryHost)
    {
        var tenant = new Tenant
        {
            Id = id,
            Name = name,
            Slug = slug,
            Status = status,
            CreatedAt = createdAt,
            UpdatedAt = updatedAt,
            PrimaryHost = primaryHost
        };
        tenant._hosts.AddRange(hosts);
        return tenant;
    }

    /// <summary>Adds a platform subdomain, serving at once.</summary>
    public Result AddHost(string host, DateTimeOffset now)
    {
        var added = Add(host, now, name => TenantHost.Platform(name, now));
        return added.IsSuccess ? Result.Success() : Result.Failure(added.Error);
    }

    /// <summary>
    /// Adds the client's own domain (task 014). It only becomes verified (and eligible as primary) after its DNS is
    /// checked with <see cref="MarkHostVerified"/>.
    /// </summary>
    public Result<HostName> AddCustomDomain(string host, DateTimeOffset now) => Add(host, now, TenantHost.Custom);

    public Result MarkHostVerified(HostName host, DateTimeOffset now)
    {
        var entry = Find(host);
        if (entry is null) return Result.Failure(TenantErrors.HostNotFound);

        if (entry.MarkVerified(now)) UpdatedAt = now;
        return Result.Success();
    }

    /// <summary>Makes <paramref name="host"/> the canonical address. A custom domain must be verified first.</summary>
    public Result SetPrimaryHost(HostName host, DateTimeOffset now)
    {
        var entry = Find(host);
        if (entry is null) return Result.Failure(TenantErrors.HostNotFound);
        if (!entry.IsVerified) return Result.Failure(TenantErrors.HostNotVerified);

        if (entry.Name != PrimaryHost)
        {
            PrimaryHost = entry.Name;
            UpdatedAt = now;
        }
        return Result.Success();
    }

    /// <summary>Removes a host other than the primary one, so the client always keeps an address.</summary>
    public Result<TenantHost> RemoveHost(HostName host, DateTimeOffset now)
    {
        var entry = Find(host);
        if (entry is null) return Result.Failure<TenantHost>(TenantErrors.HostNotFound);
        if (entry.Name == PrimaryHost) return Result.Failure<TenantHost>(TenantErrors.PrimaryHostRemoval);

        _hosts.Remove(entry);
        UpdatedAt = now;
        return Result.Success(entry);
    }

    private Result<HostName> Add(string host, DateTimeOffset now, Func<HostName, TenantHost> create)
    {
        var hostName = HostName.Create(host);
        if (hostName.IsFailure)
            return hostName;

        if (Find(hostName.Value) is not null)
            return Result.Failure<HostName>(TenantErrors.HostAlreadyRegistered);

        _hosts.Add(create(hostName.Value));
        UpdatedAt = now;
        return hostName;
    }

    private TenantHost? Find(HostName host) => _hosts.FirstOrDefault(h => h.Name == host);

    public Result Suspend(DateTimeOffset now)
    {
        if (Status == TenantStatus.Suspended)
            return Result.Failure(TenantErrors.AlreadySuspended);

        Status = TenantStatus.Suspended;
        UpdatedAt = now;
        return Result.Success();
    }

    public Result Reactivate(DateTimeOffset now)
    {
        if (Status != TenantStatus.Suspended)
            return Result.Failure(TenantErrors.NotSuspended);

        Status = TenantStatus.Active;
        UpdatedAt = now;
        return Result.Success();
    }

    // 3-63 chars, lowercase letters, digits and inner hyphens: usable as a DNS label.
    [GeneratedRegex("^[a-z0-9][a-z0-9-]{1,61}[a-z0-9]$")]
    private static partial Regex SlugPattern();
}
