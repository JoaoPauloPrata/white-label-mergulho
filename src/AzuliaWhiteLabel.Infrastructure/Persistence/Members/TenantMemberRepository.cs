using AzuliaWhiteLabel.Application.Common.Interfaces;
using AzuliaWhiteLabel.Application.Members;
using AzuliaWhiteLabel.Domain.Access;
using AzuliaWhiteLabel.Domain.Members;
using Dapper;

namespace AzuliaWhiteLabel.Infrastructure.Persistence.Members;

internal sealed class TenantMemberRepository(DbSession session, ITenantContext tenant) : ITenantMemberRepository
{
    public async Task<TenantMember?> GetAsync(Guid userId, CancellationToken ct)
    {
        const string sql = """
            select user_id, role, created_at, updated_at
            from tenant_members
            where tenant_id = @TenantId and user_id = @UserId;

            select school_id, role, sees_all_classes, is_active
            from school_members
            where tenant_id = @TenantId and user_id = @UserId
            order by created_at;
            """;

        var connection = await session.GetConnectionAsync(ct);
        await using var grid = await connection.QueryMultipleAsync(new CommandDefinition(
            sql, new { tenant.TenantId, UserId = userId }, session.Transaction, cancellationToken: ct));

        var row = await grid.ReadSingleOrDefaultAsync<MemberRow>();
        if (row is null) return null;

        var schools = (await grid.ReadAsync<SchoolMembershipRow>())
            .Select(s => new SchoolMembership(s.SchoolId, DbEnum.Parse<SchoolRole>(s.Role), s.SeesAllClasses, s.IsActive));

        return TenantMember.Restore(tenant.TenantId, row.UserId, row.Role == AdminRole, row.CreatedAt, row.UpdatedAt, schools);
    }

    public async Task AddAsync(TenantMember member, CancellationToken ct)
    {
        EnsureTenant(member);
        const string sql = """
            insert into tenant_members (tenant_id, user_id, role, created_at, updated_at)
            values (@TenantId, @UserId, @Role, @CreatedAt, @UpdatedAt);
            """;

        var connection = await session.GetConnectionAsync(ct);
        await connection.ExecuteAsync(new CommandDefinition(sql, new
        {
            member.TenantId, member.UserId, Role = RoleOf(member), member.CreatedAt, member.UpdatedAt
        }, session.Transaction, cancellationToken: ct));

        await SaveSchoolsAsync(member, ct);
    }

    public async Task UpdateAsync(TenantMember member, CancellationToken ct)
    {
        EnsureTenant(member);
        const string sql = """
            update tenant_members set role = @Role, updated_at = @UpdatedAt
            where tenant_id = @TenantId and user_id = @UserId;
            """;

        var connection = await session.GetConnectionAsync(ct);
        await connection.ExecuteAsync(new CommandDefinition(
            sql, new { member.TenantId, member.UserId, Role = RoleOf(member), member.UpdatedAt }, session.Transaction, cancellationToken: ct));

        await SaveSchoolsAsync(member, ct);
    }

    // Memberships are never deleted by the aggregate (leaving a school deactivates it), so an upsert is enough.
    private async Task SaveSchoolsAsync(TenantMember member, CancellationToken ct)
    {
        const string sql = """
            insert into school_members
                (tenant_id, school_id, user_id, role, sees_all_classes, is_active, created_at, updated_at)
            values (@TenantId, @SchoolId, @UserId, @Role, @SeesAllClasses, @IsActive, @UpdatedAt, @UpdatedAt)
            on conflict (tenant_id, school_id, user_id) do update
            set role = excluded.role,
                sees_all_classes = excluded.sees_all_classes,
                is_active = excluded.is_active,
                updated_at = excluded.updated_at
            where (school_members.role, school_members.sees_all_classes, school_members.is_active)
                  is distinct from (excluded.role, excluded.sees_all_classes, excluded.is_active);
            """;

        var connection = await session.GetConnectionAsync(ct);
        await connection.ExecuteAsync(new CommandDefinition(sql, member.Schools.Select(s => new
        {
            member.TenantId,
            s.SchoolId,
            member.UserId,
            Role = DbEnum.Format(s.Role),
            s.SeesAllClasses,
            s.IsActive,
            member.UpdatedAt
        }), session.Transaction, cancellationToken: ct));
    }

    private const string AdminRole = "admin";

    private static string RoleOf(TenantMember member) => member.IsTenantAdmin ? AdminRole : "member";

    private void EnsureTenant(TenantMember member)
    {
        if (member.TenantId != tenant.TenantId)
            throw new InvalidOperationException("The member belongs to another tenant.");
    }

    private sealed record MemberRow(Guid UserId, string Role, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);

    private sealed record SchoolMembershipRow(Guid SchoolId, string Role, bool SeesAllClasses, bool IsActive);
}
