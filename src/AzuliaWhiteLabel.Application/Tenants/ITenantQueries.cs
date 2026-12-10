using AzuliaWhiteLabel.Application.Tenants.Queries.GetCurrentTenant;

namespace AzuliaWhiteLabel.Application.Tenants;

public interface ITenantQueries
{
    Task<CurrentTenantDto?> GetByIdAsync(Guid id, CancellationToken ct);
}
