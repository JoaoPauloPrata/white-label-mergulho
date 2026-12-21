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

            select host, is_custom, verified_at, is_primary
            from tenant_hosts where tenant_id = @Id order by created_at, host;
            """;

        var connection = await session.GetConnectionAsync(ct);
        await using var grid = await connection.QueryMultipleAsync(
            new CommandDefinition(sql, new { Id = id }, session.Transaction, cancellationToken: ct));

        var row = await grid.ReadSingleOrDefaultAsync<TenantRow>();
        if (row is null) return null;

        var hosts = (await grid.ReadAsync<TenantHostRow>()).ToList();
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

        await SaveHostsAsync(tenant, ct);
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

        await SaveHostsAsync(tenant, ct);
    }

    // Removed hosts are deleted, new ones inserted, the others updated. A host owned by another tenant violates the
    // primary key on purpose. The primary flag is cleared before it is set, so the one-primary index never sees two.
    private async Task SaveHostsAsync(Tenant tenant, CancellationToken ct)
    {
        const string delete = "delete from tenant_hosts where tenant_id = @TenantId and not (host = any(@Hosts));";
        const string insert = """
            insert into tenant_hosts (host, tenant_id, created_at, is_custom, verified_at)
            select @Host, @TenantId, @CreatedAt, @IsCustom, @VerifiedAt
            where not exists (select 1 from tenant_hosts where host = @Host and tenant_id = @TenantId);
            """;
        const string update = """
            update tenant_hosts set verified_at = @VerifiedAt, is_primary = false
            where host = @Host and tenant_id = @TenantId;
            """;
        const string primary = "update tenant_hosts set is_primary = true where host = @Host and tenant_id = @TenantId;";

        var hosts = tenant.HostEntries.Select(h => new
        {
            Host = h.Name.Value, TenantId = tenant.Id, CreatedAt = tenant.UpdatedAt, h.IsCustom, h.VerifiedAt
        }).ToList();

        var connection = await session.GetConnectionAsync(ct);
        await connection.ExecuteAsync(new CommandDefinition(
            delete, new { TenantId = tenant.Id, Hosts = hosts.Select(h => h.Host).ToArray() }, session.Transaction,
            cancellationToken: ct));
        await connection.ExecuteAsync(new CommandDefinition(insert, hosts, session.Transaction, cancellationToken: ct));
        await connection.ExecuteAsync(new CommandDefinition(update, hosts, session.Transaction, cancellationToken: ct));
        await connection.ExecuteAsync(new CommandDefinition(
            primary, new { Host = tenant.PrimaryHost.Value, TenantId = tenant.Id }, session.Transaction, cancellationToken: ct));
    }
}
