using AzuliaWhiteLabel.Application.Access;
using AzuliaWhiteLabel.Application.Common.Interfaces;
using AzuliaWhiteLabel.Domain.Access;
using AzuliaWhiteLabel.Domain.Schools;
using Dapper;

namespace AzuliaWhiteLabel.Infrastructure.Persistence.Access;

/// <summary>Scoped: the access of a user is read once per request, even when several filters ask for it.</summary>
internal sealed class AccessQueries(DbSession session, ITenantContext tenant) : IAccessQueries
{
    private readonly Dictionary<Guid, UserAccess> _loaded = [];

    public async Task<UserAccess> GetUserAccessAsync(Guid userId, CancellationToken ct)
    {
        if (_loaded.TryGetValue(userId, out var cached))
            return cached;

        var access = await LoadAsync(userId, ct);
        _loaded[userId] = access;
        return access;
    }

    private async Task<UserAccess> LoadAsync(Guid userId, CancellationToken ct)
    {
        // Admins reach every school of the tenant; everybody else, the schools of their active memberships.
        const string sql = """
            select exists (select 1 from platform_admins where user_id = @UserId) as is_platform_admin,
                   coalesce((select role = 'admin' from tenant_members
                             where tenant_id = @TenantId and user_id = @UserId), false) as is_tenant_admin,
                   coalesce((select must_change_password from profiles where user_id = @UserId), false)
                       as must_change_password,
                   coalesce((select cpf is not null and phone is not null and birth_date is not null
                             from profiles where user_id = @UserId), false) as profile_complete;

            select s.id as school_id, s.name as school_name, s.kind as school_kind, s.status as school_status,
                   m.role, m.sees_all_classes
            from school_members m
            join schools s on s.tenant_id = m.tenant_id and s.id = m.school_id
            where m.tenant_id = @TenantId and m.user_id = @UserId and m.is_active;

            select id as school_id, name as school_name, kind as school_kind, status as school_status
            from schools
            where tenant_id = @TenantId;
            """;

        var connection = await session.GetConnectionAsync(ct);
        await using var grid = await connection.QueryMultipleAsync(new CommandDefinition(
            sql, new { tenant.TenantId, UserId = userId }, session.Transaction, cancellationToken: ct));

        var flags = await grid.ReadSingleAsync<AdminFlags>();
        var memberships = (await grid.ReadAsync<MembershipRow>()).ToList();
        var allSchools = (await grid.ReadAsync<SchoolRow>()).ToList();

        if (flags.IsPlatformAdmin || flags.IsTenantAdmin)
        {
            var adminRole = flags.IsPlatformAdmin ? Role.PlatformAdmin : Role.TenantAdmin;
            return new UserAccess(flags.IsPlatformAdmin, flags.IsTenantAdmin, allSchools
                .Select(s => new SchoolAccess(s.SchoolId, s.SchoolName, DbEnum.Parse<SchoolKind>(s.SchoolKind),
                    DbEnum.Parse<SchoolStatus>(s.SchoolStatus), adminRole, SeesAllClasses: true))
                .ToList(), flags.MustChangePassword, flags.ProfileComplete);
        }

        return new UserAccess(false, false, memberships
            .Select(m => new SchoolAccess(m.SchoolId, m.SchoolName, DbEnum.Parse<SchoolKind>(m.SchoolKind),
                DbEnum.Parse<SchoolStatus>(m.SchoolStatus), DbEnum.Parse<SchoolRole>(m.Role).ToRole(), m.SeesAllClasses))
            .ToList(), flags.MustChangePassword, flags.ProfileComplete);
    }

    private sealed record AdminFlags(bool IsPlatformAdmin, bool IsTenantAdmin, bool MustChangePassword, bool ProfileComplete);

    private sealed record MembershipRow(
        Guid SchoolId, string SchoolName, string SchoolKind, string SchoolStatus, string Role, bool SeesAllClasses);

    private sealed record SchoolRow(Guid SchoolId, string SchoolName, string SchoolKind, string SchoolStatus);
}
