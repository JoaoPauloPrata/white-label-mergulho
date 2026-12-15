using AzuliaWhiteLabel.Application.Common.Interfaces;
using AzuliaWhiteLabel.Application.Members;
using Dapper;

namespace AzuliaWhiteLabel.Infrastructure.Persistence.Members;

internal sealed class TeamQueries(DbSession session, ITenantContext tenant) : ITeamQueries
{
    public async Task<IReadOnlyList<TeamMemberDto>> ListAsync(Guid schoolId, bool withContact, CancellationToken ct)
    {
        const string sql = """
            select m.user_id, coalesce(p.full_name, '') as full_name, m.role, m.sees_all_classes, m.is_active,
                   case when @WithContact then p.email end as email,
                   case when @WithContact then p.phone end as phone
            from school_members m
            left join profiles p on p.user_id = m.user_id
            where m.tenant_id = @TenantId and m.school_id = @SchoolId
            order by m.is_active desc, lower(coalesce(p.full_name, ''));
            """;

        var connection = await session.GetConnectionAsync(ct);
        var rows = await connection.QueryAsync<TeamMemberDto>(new CommandDefinition(
            sql, new { tenant.TenantId, SchoolId = schoolId, WithContact = withContact }, session.Transaction,
            cancellationToken: ct));
        return rows.Select(r => r with { Role = DbEnum.Camel(r.Role) }).ToList();
    }
}
