using AzuliaWhiteLabel.Application.Common.Interfaces;
using AzuliaWhiteLabel.Application.Schools.Queries;
using Dapper;

namespace AzuliaWhiteLabel.Infrastructure.Persistence.Schools;

internal sealed class SchoolQueries(DbSession session, ITenantContext tenant) : ISchoolQueries
{
    public async Task<IReadOnlyList<SchoolListItemDto>> ListAsync(string? search, CancellationToken ct)
    {
        const string sql = """
            select s.id, s.name, s.city, s.state, s.kind, s.status,
                   coalesce(array_agg(p.full_name order by p.full_name)
                            filter (where p.full_name is not null), '{}') as managers
            from schools s
            left join school_members m
                   on m.tenant_id = s.tenant_id and m.school_id = s.id and m.role = 'manager' and m.is_active
            left join profiles p on p.user_id = m.user_id
            where s.tenant_id = @TenantId
              and (cast(@Search as text) is null
                   or s.name ilike '%' || @Search || '%' or s.city ilike '%' || @Search || '%')
            group by s.id
            order by lower(s.name);
            """;

        var connection = await session.GetConnectionAsync(ct);
        var rows = await connection.QueryAsync<ListRow>(new CommandDefinition(sql,
            new { tenant.TenantId, Search = string.IsNullOrWhiteSpace(search) ? null : search.Trim() },
            session.Transaction, cancellationToken: ct));

        return rows.Select(r => new SchoolListItemDto(
            r.Id, r.Name, r.City, r.State, DbEnum.Camel(r.Kind), DbEnum.Camel(r.Status), r.Managers)).ToList();
    }

    public async Task<SchoolDto?> GetAsync(Guid id, CancellationToken ct)
    {
        const string sql = """
            select id, name, city, state, zip_code, kind, status
            from schools where tenant_id = @TenantId and id = @Id;
            """;

        var connection = await session.GetConnectionAsync(ct);
        var row = await connection.QuerySingleOrDefaultAsync<SchoolDto>(new CommandDefinition(
            sql, new { tenant.TenantId, Id = id }, session.Transaction, cancellationToken: ct));

        return row is null ? null : row with { Kind = DbEnum.Camel(row.Kind), Status = DbEnum.Camel(row.Status) };
    }

    // A class, not a positional record: Dapper only binds text[] to string[] through a property.
    private sealed class ListRow
    {
        public Guid Id { get; init; }
        public string Name { get; init; } = null!;
        public string? City { get; init; }
        public string? State { get; init; }
        public string Kind { get; init; } = null!;
        public string Status { get; init; } = null!;
        public string[] Managers { get; init; } = [];
    }
}
