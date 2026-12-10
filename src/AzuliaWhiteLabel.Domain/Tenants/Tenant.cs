using System.Text.RegularExpressions;
using AzuliaWhiteLabel.Domain.Common;

namespace AzuliaWhiteLabel.Domain.Tenants;

/// <summary>
/// A white-label client. Requests are matched to a tenant by host; a suspended tenant is blocked.
/// </summary>
public sealed partial class Tenant : Entity
{
    private const int MaxNameLength = 200;

    private readonly List<HostName> _hosts = [];

    private Tenant() { }

    public string Name { get; private set; } = null!;

    /// <summary>Stable technical identifier (e.g. storage prefixes, platform subdomain).</summary>
    public string Slug { get; private set; } = null!;

    public TenantStatus Status { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public IReadOnlyList<HostName> Hosts => _hosts.AsReadOnly();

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
            UpdatedAt = now
        };
        tenant._hosts.Add(hostName.Value);

        return Result.Success(tenant);
    }

    // Persistence only: rebuilds the aggregate from stored state without re-running invariants.
    public static Tenant Restore(Guid id, string name, string slug, TenantStatus status,
        DateTimeOffset createdAt, DateTimeOffset updatedAt, IEnumerable<HostName> hosts)
    {
        var tenant = new Tenant
        {
            Id = id,
            Name = name,
            Slug = slug,
            Status = status,
            CreatedAt = createdAt,
            UpdatedAt = updatedAt
        };
        tenant._hosts.AddRange(hosts);
        return tenant;
    }

    public Result AddHost(string host, DateTimeOffset now)
    {
        var hostName = HostName.Create(host);
        if (hostName.IsFailure)
            return hostName;

        if (_hosts.Contains(hostName.Value))
            return Result.Failure(TenantErrors.HostAlreadyRegistered);

        _hosts.Add(hostName.Value);
        UpdatedAt = now;
        return Result.Success();
    }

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
