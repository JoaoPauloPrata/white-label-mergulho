using AzuliaWhiteLabel.Application.Platform;
using Dapper;

namespace AzuliaWhiteLabel.Infrastructure.Persistence.Platform;

/// <summary>Platform-level reads: the tenant registry is the one place where no tenant filter applies.</summary>
internal sealed class PlatformQueries(DbSession session) : IPlatformQueries, IPlatformAdmins
{
    public async Task<IReadOnlyList<TenantListItemDto>> ListTenantsAsync(string? search, CancellationToken ct)
    {
        var rows = await (await session.GetConnectionAsync(ct)).QueryAsync<Row>(new CommandDefinition("""
            select t.id, t.name, t.slug, t.status, t.created_at,
                   coalesce((select array_agg(h.host order by h.created_at) from tenant_hosts h where h.tenant_id = t.id), '{}') as hosts,
                   (select h.host from tenant_hosts h where h.tenant_id = t.id and h.is_primary) as primary_host,
                   (select count(*) from schools s where s.tenant_id = t.id)::int as schools,
                   (select count(*) from students st where st.tenant_id = t.id and st.is_active)::int as active_students
            from tenants t
            where cast(@Search as text) is null or t.name ilike '%' || @Search || '%' or t.slug ilike '%' || @Search || '%'
            order by lower(t.name);
            """, new { Search = string.IsNullOrWhiteSpace(search) ? null : search.Trim() }, session.Transaction,
            cancellationToken: ct));
        return rows.Select(r => new TenantListItemDto(r.Id, r.Name, r.Slug, r.Status, r.Hosts, r.PrimaryHost, r.Schools, r.ActiveStudents,
            r.CreatedAt)).ToList();
    }

    public async Task<bool> SlugExistsAsync(string slug, CancellationToken ct)
        => await (await session.GetConnectionAsync(ct)).ExecuteScalarAsync<bool>(new CommandDefinition(
            "select exists (select 1 from tenants where slug = @Slug);", new { Slug = slug }, session.Transaction,
            cancellationToken: ct));

    public async Task<bool> IsPlatformAdminAsync(Guid userId, CancellationToken ct)
        => await (await session.GetConnectionAsync(ct)).ExecuteScalarAsync<bool>(new CommandDefinition(
            "select exists (select 1 from platform_admins where user_id = @UserId);", new { UserId = userId }, session.Transaction,
            cancellationToken: ct));

    private sealed class Row
    {
        public Guid Id { get; init; }
        public string Name { get; init; } = null!;
        public string Slug { get; init; } = null!;
        public string Status { get; init; } = null!;
        public DateTimeOffset CreatedAt { get; init; }
        public string[] Hosts { get; init; } = [];
        public string PrimaryHost { get; init; } = null!;
        public int Schools { get; init; }
        public int ActiveStudents { get; init; }
    }
}
