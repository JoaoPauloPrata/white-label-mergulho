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
        var audiences = (await connection.QueryAsync<(Guid UserId, Guid AudienceId)>(new CommandDefinition(
            "select user_id, audience_id from school_member_audiences where tenant_id = @TenantId and school_id = @SchoolId;",
            new { tenant.TenantId, SchoolId = schoolId }, session.Transaction, cancellationToken: ct))).ToLookup(a => a.UserId, a => a.AudienceId);
        return rows.Select(r => r with { Role = DbEnum.Camel(r.Role), AudienceIds = audiences[r.UserId].ToList() }).ToList();
    }

    public async Task<bool> SetAudiencesAsync(Guid schoolId, Guid userId, IReadOnlyList<Guid> audienceIds, CancellationToken ct)
    {
        var connection = await session.GetConnectionAsync(ct);
        var args = new { tenant.TenantId, SchoolId = schoolId, UserId = userId, Ids = audienceIds.ToArray() };
        if (!await connection.ExecuteScalarAsync<bool>(new CommandDefinition(
                "select exists (select 1 from school_members where tenant_id = @TenantId and school_id = @SchoolId and user_id = @UserId);",
                args, session.Transaction, cancellationToken: ct)))
            return false;
        await connection.ExecuteAsync(new CommandDefinition("""
            delete from school_member_audiences where tenant_id = @TenantId and school_id = @SchoolId and user_id = @UserId;
            insert into school_member_audiences (tenant_id, school_id, user_id, audience_id)
            select @TenantId, @SchoolId, @UserId, unnest(@Ids);
            """, args, session.Transaction, cancellationToken: ct));
        return true;
    }

    public async Task<int> CountAudiencesAsync(IReadOnlyList<Guid> audienceIds, CancellationToken ct)
        => await (await session.GetConnectionAsync(ct)).ExecuteScalarAsync<int>(new CommandDefinition(
            "select count(*)::int from audiences where tenant_id = @TenantId and id = any(@Ids);",
            new { tenant.TenantId, Ids = audienceIds.ToArray() }, session.Transaction, cancellationToken: ct));
}
