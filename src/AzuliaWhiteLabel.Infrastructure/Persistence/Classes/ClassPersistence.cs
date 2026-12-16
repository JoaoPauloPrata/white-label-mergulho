using AzuliaWhiteLabel.Application.Classes;
using AzuliaWhiteLabel.Application.Common.Interfaces;
using AzuliaWhiteLabel.Domain.Classes;
using Dapper;

namespace AzuliaWhiteLabel.Infrastructure.Persistence.Classes;

/// <summary>
/// The class visibility rule in SQL, shared by every query over classes and students. Parameters: @TenantId,
/// @SchoolId, @UserId and @SeesAll (from <see cref="ISchoolScope"/>). Alias <c>cg</c> is the class group.
/// </summary>
internal static class ClassScopeSql
{
    public const string VisibleClass = """
        (@SeesAll
         or cg.teacher_id = @UserId
         or exists (select 1 from class_group_coordinators cc
                    where cc.tenant_id = cg.tenant_id and cc.class_group_id = cg.id and cc.user_id = @UserId))
        """;

    public static object Parameters(ITenantContext tenant, ISchoolScope scope, ICurrentUser user) => new
    {
        tenant.TenantId, scope.SchoolId, user.UserId, SeesAll = scope.SeesEveryClass
    };
}

internal sealed class ClassVisibility(DbSession session, ITenantContext tenant, ISchoolScope scope, ICurrentUser user)
    : IClassVisibility
{
    public async Task<bool> CanSeeAsync(Guid classGroupId, CancellationToken ct)
    {
        var parameters = new DynamicParameters(ClassScopeSql.Parameters(tenant, scope, user));
        parameters.Add("Id", classGroupId);
        return await (await session.GetConnectionAsync(ct)).ExecuteScalarAsync<bool>(new CommandDefinition($"""
            select exists (select 1 from class_groups cg
                           where cg.tenant_id = @TenantId and cg.school_id = @SchoolId and cg.id = @Id
                             and {ClassScopeSql.VisibleClass});
            """, parameters, session.Transaction, cancellationToken: ct));
    }
}

internal sealed class ClassGroupRepository(DbSession session, ITenantContext tenant) : IClassGroupRepository
{
    private const string Select = """
        select id, tenant_id, school_id, name, level_id, teacher_id, capacity, location, audience_id, is_active, holding_kind,
               created_at, updated_at
        from class_groups
        """;

    public Task<ClassGroup?> GetAsync(Guid id, CancellationToken ct)
        => LoadAsync($"{Select} where tenant_id = @TenantId and id = @Id;", new { tenant.TenantId, Id = id }, ct);

    public Task<ClassGroup?> GetHoldingAsync(Guid schoolId, HoldingKind kind, CancellationToken ct)
        => LoadAsync($"{Select} where tenant_id = @TenantId and school_id = @SchoolId and holding_kind = @Kind;",
            new { tenant.TenantId, SchoolId = schoolId, Kind = DbEnum.Format(kind) }, ct);

    public async Task AddAsync(ClassGroup group, CancellationToken ct)
    {
        await (await session.GetConnectionAsync(ct)).ExecuteAsync(new CommandDefinition("""
            insert into class_groups (id, tenant_id, school_id, name, level_id, teacher_id, capacity, location, audience_id,
                                      is_active, holding_kind, created_at, updated_at)
            values (@Id, @TenantId, @SchoolId, @Name, @LevelId, @TeacherId, @Capacity, @Location, @AudienceId, @IsActive,
                    @HoldingKind, @CreatedAt, @UpdatedAt);
            """, Row(group), session.Transaction, cancellationToken: ct));
        await SaveChildrenAsync(group, ct);
    }

    public async Task UpdateAsync(ClassGroup group, CancellationToken ct)
    {
        await (await session.GetConnectionAsync(ct)).ExecuteAsync(new CommandDefinition("""
            update class_groups
            set name = @Name, level_id = @LevelId, teacher_id = @TeacherId, capacity = @Capacity, location = @Location,
                audience_id = @AudienceId, is_active = @IsActive, updated_at = @UpdatedAt
            where tenant_id = @TenantId and id = @Id;
            """, Row(group), session.Transaction, cancellationToken: ct));
        await SaveChildrenAsync(group, ct);
    }

    private async Task SaveChildrenAsync(ClassGroup group, CancellationToken ct)
    {
        var connection = await session.GetConnectionAsync(ct);
        await connection.ExecuteAsync(new CommandDefinition("""
            delete from class_schedules where tenant_id = @TenantId and class_group_id = @Id;
            delete from class_group_coordinators where tenant_id = @TenantId and class_group_id = @Id;
            """, new { group.TenantId, group.Id }, session.Transaction, cancellationToken: ct));
        await connection.ExecuteAsync(new CommandDefinition("""
            insert into class_schedules (tenant_id, class_group_id, weekday, start_time, end_time)
            values (@TenantId, @ClassGroupId, @Weekday, @Start, @End);
            """, group.Schedules.Select(s => new { group.TenantId, ClassGroupId = group.Id, Weekday = (short)s.Weekday, s.Start, s.End }),
            session.Transaction, cancellationToken: ct));
        await connection.ExecuteAsync(new CommandDefinition("""
            insert into class_group_coordinators (tenant_id, class_group_id, user_id) values (@TenantId, @ClassGroupId, @UserId);
            """, group.CoordinatorIds.Select(u => new { group.TenantId, ClassGroupId = group.Id, UserId = u }),
            session.Transaction, cancellationToken: ct));
    }

    private async Task<ClassGroup?> LoadAsync(string sql, object parameters, CancellationToken ct)
    {
        var connection = await session.GetConnectionAsync(ct);
        var row = await connection.QuerySingleOrDefaultAsync<GroupRow>(new CommandDefinition(sql, parameters, session.Transaction,
            cancellationToken: ct));
        if (row is null) return null;

        await using var grid = await connection.QueryMultipleAsync(new CommandDefinition("""
            select weekday, start_time, end_time from class_schedules where tenant_id = @TenantId and class_group_id = @Id;
            select user_id from class_group_coordinators where tenant_id = @TenantId and class_group_id = @Id;
            """, new { tenant.TenantId, row.Id }, session.Transaction, cancellationToken: ct));
        var schedules = (await grid.ReadAsync<ScheduleRow>()).Select(s => new ClassSchedule(s.Weekday, s.StartTime, s.EndTime)).ToList();
        var coordinators = (await grid.ReadAsync<Guid>()).ToList();

        return ClassGroup.Restore(row.Id, row.TenantId, row.SchoolId, row.Name, row.LevelId, row.TeacherId, row.Capacity,
            row.Location, row.AudienceId, row.IsActive, row.HoldingKind is null ? null : DbEnum.Parse<HoldingKind>(row.HoldingKind),
            row.CreatedAt, row.UpdatedAt, schedules, coordinators);
    }

    private static object Row(ClassGroup g) => new
    {
        g.Id, g.TenantId, g.SchoolId, g.Name, g.LevelId, g.TeacherId, g.Capacity, g.Location, g.AudienceId, g.IsActive,
        HoldingKind = g.Holding is { } kind ? DbEnum.Format(kind) : null, g.CreatedAt, g.UpdatedAt
    };

    private sealed record GroupRow(Guid Id, Guid TenantId, Guid SchoolId, string Name, Guid? LevelId, Guid? TeacherId,
        int? Capacity, string? Location, Guid? AudienceId, bool IsActive, string? HoldingKind, DateTimeOffset CreatedAt,
        DateTimeOffset UpdatedAt);

    private sealed record ScheduleRow(short Weekday, TimeOnly StartTime, TimeOnly EndTime);
}

internal sealed class ClassQueries(DbSession session, ITenantContext tenant, ISchoolScope scope, ICurrentUser user)
    : IClassQueries
{
    public async Task<IReadOnlyList<ClassGroupListItemDto>> ListAsync(bool includeInactive, CancellationToken ct)
    {
        var sql = $"""
            select cg.id, cg.name, l.name as level_name, cg.level_id, p.full_name as teacher_name, cg.teacher_id, cg.capacity,
                   cg.location, cg.audience_id, cg.is_active, cg.holding_kind,
                   (select count(*) from enrollments e
                    where e.tenant_id = cg.tenant_id and e.class_group_id = cg.id and e.status = 'active')::int as active_enrollments,
                   exists (select 1 from enrollments e join students s on s.tenant_id = e.tenant_id and s.id = e.student_id
                           where e.tenant_id = cg.tenant_id and e.class_group_id = cg.id and e.status = 'active'
                             and s.special_attention) as has_special_attention
            from class_groups cg
            left join levels l on l.tenant_id = cg.tenant_id and l.id = cg.level_id
            left join profiles p on p.user_id = cg.teacher_id
            where cg.tenant_id = @TenantId and cg.school_id = @SchoolId and (@IncludeInactive or cg.is_active)
              and {ClassScopeSql.VisibleClass}
            order by cg.holding_kind nulls first, lower(cg.name);

            select s.class_group_id, s.weekday, s.start_time, s.end_time
            from class_schedules s join class_groups cg on cg.tenant_id = s.tenant_id and cg.id = s.class_group_id
            where s.tenant_id = @TenantId and cg.school_id = @SchoolId
            order by s.weekday, s.start_time;
            """;
        var parameters = new DynamicParameters(ClassScopeSql.Parameters(tenant, scope, user));
        parameters.Add("IncludeInactive", includeInactive);

        await using var grid = await (await session.GetConnectionAsync(ct)).QueryMultipleAsync(new CommandDefinition(
            sql, parameters, session.Transaction, cancellationToken: ct));
        var rows = (await grid.ReadAsync<ListRow>()).ToList();
        var schedules = (await grid.ReadAsync<ScheduleRow>()).ToLookup(s => s.ClassGroupId);

        return rows.Select(r => new ClassGroupListItemDto(r.Id, r.Name, r.LevelName, r.LevelId, r.TeacherName, r.TeacherId,
            r.Capacity, r.Location, r.AudienceId, r.IsActive, r.HoldingKind is null ? null : DbEnum.Camel(r.HoldingKind),
            r.ActiveEnrollments, r.HasSpecialAttention,
            schedules[r.Id].Select(s => new ScheduleDto(s.Weekday, s.StartTime, s.EndTime)).ToList())).ToList();
    }

    public async Task<ClassGroupDto?> GetAsync(Guid id, CancellationToken ct)
    {
        var group = await new ClassGroupRepository(session, tenant).GetAsync(id, ct);
        return group is null || group.SchoolId != scope.SchoolId
            ? null
            : new ClassGroupDto(group.Id, group.Name, group.LevelId, group.TeacherId, group.Capacity, group.Location,
                group.AudienceId, group.IsActive, group.Holding is { } kind ? DbEnum.Camel(DbEnum.Format(kind)) : null,
                group.Schedules.Select(s => new ScheduleDto(s.Weekday, s.Start, s.End)).ToList(), group.CoordinatorIds);
    }

    public async Task<IReadOnlyList<StaffOptionDto>> StaffAsync(CancellationToken ct)
    {
        var rows = await (await session.GetConnectionAsync(ct)).QueryAsync<StaffOptionDto>(new CommandDefinition("""
            select m.user_id, coalesce(p.full_name, '') as full_name, m.role
            from school_members m left join profiles p on p.user_id = m.user_id
            where m.tenant_id = @TenantId and m.school_id = @SchoolId and m.is_active and m.role <> 'licensee'
            order by lower(coalesce(p.full_name, ''));
            """, new { tenant.TenantId, scope.SchoolId }, session.Transaction, cancellationToken: ct));
        return rows.Select(r => r with { Role = DbEnum.Camel(r.Role) }).ToList();
    }

    private sealed record ListRow(Guid Id, string Name, string? LevelName, Guid? LevelId, string? TeacherName, Guid? TeacherId,
        int? Capacity, string? Location, Guid? AudienceId, bool IsActive, string? HoldingKind, int ActiveEnrollments,
        bool HasSpecialAttention);

    private sealed record ScheduleRow(Guid ClassGroupId, short Weekday, TimeOnly StartTime, TimeOnly EndTime);
}
