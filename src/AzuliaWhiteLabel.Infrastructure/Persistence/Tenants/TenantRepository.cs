using AzuliaWhiteLabel.Application.Tenants;
using AzuliaWhiteLabel.Domain.Tenants;
using Dapper;

namespace AzuliaWhiteLabel.Infrastructure.Persistence.Tenants;

internal sealed class TenantRepository(DbSession session) : ITenantRepository
{
    public async Task<Tenant?> GetByIdAsync(Guid id, CancellationToken ct)
    {
        const string sql = """
            select id, name, slug, status, created_at, updated_at
            from tenants where id = @Id;

            select host from tenant_hosts where tenant_id = @Id order by created_at, host;
            """;

        var connection = await session.GetConnectionAsync(ct);
        await using var grid = await connection.QueryMultipleAsync(
            new CommandDefinition(sql, new { Id = id }, session.Transaction, cancellationToken: ct));

        var row = await grid.ReadSingleOrDefaultAsync<TenantRow>();
        if (row is null) return null;

        var hosts = await grid.ReadAsync<string>();
        return row.ToDomain(hosts);
    }

    public async Task<bool> HostExistsAsync(HostName host, CancellationToken ct)
    {
        const string sql = "select exists (select 1 from tenant_hosts where host = @Host);";

        var connection = await session.GetConnectionAsync(ct);
        return await connection.ExecuteScalarAsync<bool>(
            new CommandDefinition(sql, new { Host = host.Value }, session.Transaction, cancellationToken: ct));
    }

    public async Task AddAsync(Tenant tenant, CancellationToken ct)
    {
        const string sql = """
            insert into tenants (id, name, slug, status, created_at, updated_at)
            values (@Id, @Name, @Slug, @Status, @CreatedAt, @UpdatedAt);
            """;

        var connection = await session.GetConnectionAsync(ct);
        await connection.ExecuteAsync(new CommandDefinition(
            sql, TenantRow.FromDomain(tenant), session.Transaction, cancellationToken: ct));

        await InsertMissingHostsAsync(tenant, ct);
    }

    public async Task UpdateAsync(Tenant tenant, CancellationToken ct)
    {
        const string sql = """
            update tenants
            set name = @Name, status = @Status, updated_at = @UpdatedAt
            where id = @Id;
            """;

        var connection = await session.GetConnectionAsync(ct);
        await connection.ExecuteAsync(new CommandDefinition(
            sql, TenantRow.FromDomain(tenant), session.Transaction, cancellationToken: ct));

        await InsertMissingHostsAsync(tenant, ct);
    }

    // The aggregate only adds hosts. A host owned by another tenant violates the primary key on purpose.
    private async Task InsertMissingHostsAsync(Tenant tenant, CancellationToken ct)
    {
        const string sql = """
            insert into tenant_hosts (host, tenant_id, created_at)
            select @Host, @TenantId, @CreatedAt
            where not exists (select 1 from tenant_hosts where host = @Host and tenant_id = @TenantId);
            """;

        var connection = await session.GetConnectionAsync(ct);
        await connection.ExecuteAsync(new CommandDefinition(
            sql,
            tenant.Hosts.Select(h => new { Host = h.Value, TenantId = tenant.Id, CreatedAt = tenant.UpdatedAt }),
            session.Transaction,
            cancellationToken: ct));
    }
}
