using AzuliaWhiteLabel.Application.Tenants;
using AzuliaWhiteLabel.Application.Tenants.Queries.GetCurrentTenant;
using Dapper;

namespace AzuliaWhiteLabel.Infrastructure.Persistence.Tenants;

internal sealed class TenantQueries(DbSession session) : ITenantQueries
{
    public async Task<CurrentTenantDto?> GetByIdAsync(Guid id, CancellationToken ct)
    {
        const string sql = "select slug, name from tenants where id = @Id;";

        var connection = await session.GetConnectionAsync(ct);
        return await connection.QuerySingleOrDefaultAsync<CurrentTenantDto>(
            new CommandDefinition(sql, new { Id = id }, session.Transaction, cancellationToken: ct));
    }
}
