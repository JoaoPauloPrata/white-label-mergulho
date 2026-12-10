using AzuliaWhiteLabel.Domain.Tenants;

namespace AzuliaWhiteLabel.Application.Tenants;

/// <summary>
/// Write side of the <see cref="Tenant"/> aggregate (with its hosts). The tenant registry is
/// platform-level data, so it is not filtered by <c>ITenantContext</c>.
/// </summary>
public interface ITenantRepository
{
    Task<Tenant?> GetByIdAsync(Guid id, CancellationToken ct);
    Task<bool> HostExistsAsync(HostName host, CancellationToken ct);
    Task AddAsync(Tenant tenant, CancellationToken ct);
    Task UpdateAsync(Tenant tenant, CancellationToken ct);
}
