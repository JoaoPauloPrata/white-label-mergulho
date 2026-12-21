using AzuliaWhiteLabel.Application.Tenants;
using AzuliaWhiteLabel.Application.Tenants.Queries.GetCurrentTenant;
using Dapper;

namespace AzuliaWhiteLabel.Infrastructure.Persistence.Tenants;

internal sealed class TenantQueries(DbSession session) : ITenantQueries
{
    public async Task<TenantSummaryDto?> GetByIdAsync(Guid id, CancellationToken ct)
    {
        const string sql = """
            select t.slug, t.name, h.host as primary_host
            from tenants t
            join tenant_hosts h on h.tenant_id = t.id and h.is_primary
            where t.id = @Id;
            """;

        var connection = await session.GetConnectionAsync(ct);
        return await connection.QuerySingleOrDefaultAsync<TenantSummaryDto>(
            new CommandDefinition(sql, new { Id = id }, session.Transaction, cancellationToken: ct));
    }
}
