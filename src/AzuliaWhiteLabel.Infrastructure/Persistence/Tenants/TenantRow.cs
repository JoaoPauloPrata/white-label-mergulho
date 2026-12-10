using AzuliaWhiteLabel.Domain.Tenants;

namespace AzuliaWhiteLabel.Infrastructure.Persistence.Tenants;

internal sealed record TenantRow(
    Guid Id, string Name, string Slug, string Status, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt)
{
    public Tenant ToDomain(IEnumerable<string> hosts) => Tenant.Restore(
        Id, Name, Slug, TenantStatusColumn.Parse(Status), CreatedAt, UpdatedAt, hosts.Select(HostName.Restore));

    public static TenantRow FromDomain(Tenant tenant) => new(
        tenant.Id, tenant.Name, tenant.Slug, TenantStatusColumn.Format(tenant.Status),
        tenant.CreatedAt, tenant.UpdatedAt);
}

/// <summary>Values of the <c>tenants.status</c> check constraint.</summary>
internal static class TenantStatusColumn
{
    public static string Format(TenantStatus status) => status switch
    {
        TenantStatus.Active => "active",
        TenantStatus.Suspended => "suspended",
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, null)
    };

    public static TenantStatus Parse(string value) => value switch
    {
        "active" => TenantStatus.Active,
        "suspended" => TenantStatus.Suspended,
        _ => throw new InvalidOperationException($"Unknown tenant status '{value}'.")
    };
}
