using AzuliaWhiteLabel.Application.Tenants.Queries.GetCurrentTenant;

namespace AzuliaWhiteLabel.Application.Tenants;

public interface ITenantQueries
{
    Task<TenantSummaryDto?> GetByIdAsync(Guid id, CancellationToken ct);
}
