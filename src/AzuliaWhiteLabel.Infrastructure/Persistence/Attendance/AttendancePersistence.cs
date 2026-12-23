using AzuliaWhiteLabel.Application.Attendance;
using AzuliaWhiteLabel.Application.Classes;
using AzuliaWhiteLabel.Application.Common.Interfaces;
using AzuliaWhiteLabel.Domain.Attendance;
using AzuliaWhiteLabel.Infrastructure.Persistence.Classes;
using Dapper;

namespace AzuliaWhiteLabel.Infrastructure.Persistence.Attendance;

internal sealed class ClassSessionRepository(DbSession session, ITenantContext tenant) : IClassSessionRepository
{
    public async Task<ClassSession?> FindAsync(Guid classGroupId, DateOnly date, TimeOnly start, CancellationToken ct)
    {
        var connection = await session.GetConnectionAsync(ct);
        var row = await connection.QuerySingleOrDefaultAsync<SessionRow>(new CommandDefinition("""
            select id, school_id, class_group_id, session_date, start_time, taken_by, taken_at from class_sessions
            where tenant_id = @TenantId and class_group_id = @ClassGroupId and session_date = @Date and start_time = @Start;
            """, new { tenant.TenantId, ClassGroupId = classGroupId, Date = date, Start = start }, session.Transaction,
            cancellationToken: ct));
        if (row is null) return null;

        var entries = await connection.QueryAsync<EntryRow>(new CommandDefinition(
            "select student_id, status, source from attendances where tenant_id = @TenantId and session_id = @Id;",
            new { tenant.TenantId, row.Id }, session.Transaction, cancellationToken: ct));
        return ClassSession.Restore(row.Id, tenant.TenantId, row.SchoolId, row.ClassGroupId, row.SessionDate, row.StartTime,
            row.TakenBy, row.TakenAt, entries.Select(e => new AttendanceEntry(e.StudentId,
                DbEnum.Parse<AttendanceStatus>(e.Status), DbEnum.Parse<AttendanceSource>(e.Source))));
    }

    public async Task SaveAsync(ClassSession classSession, CancellationToken ct)
    {
        var connection = await session.GetConnectionAsync(ct);

        // If another request created the same lesson in the meantime, the unique key turns this into an update and
        // the attendances go to that one session.
        var id = await connection.ExecuteScalarAsync<Guid>(new CommandDefinition("""
            insert into class_sessions (id, tenant_id, school_id, class_group_id, session_date, start_time, taken_by, taken_at)
            values (@Id, @TenantId, @SchoolId, @ClassGroupId, @Date, @Start, @TakenBy, @TakenAt)
            on conflict (tenant_id, class_group_id, session_date, start_time)
            do update set taken_by = excluded.taken_by, taken_at = excluded.taken_at
            returning id;
            """, new
            {
                classSession.Id, classSession.TenantId, classSession.SchoolId, classSession.ClassGroupId,
                classSession.Date, classSession.Start, classSession.TakenBy, classSession.TakenAt
            }, session.Transaction, cancellationToken: ct));

        await connection.ExecuteAsync(new CommandDefinition("""
            insert into attendances (tenant_id, session_id, student_id, status, source, recorded_at)
            values (@TenantId, @SessionId, @StudentId, @Status, @Source, @RecordedAt)
            on conflict (tenant_id, session_id, student_id)
            do update set status = excluded.status, source = excluded.source, recorded_at = excluded.recorded_at;
            """, classSession.Entries.Select(e => new
            {
                classSession.TenantId, SessionId = id, e.StudentId, Status = DbEnum.Format(e.Status),
                Source = DbEnum.Format(e.Source), RecordedAt = classSession.TakenAt
            }), session.Transaction, cancellationToken: ct));
    }

    private sealed record SessionRow(Guid Id, Guid SchoolId, Guid ClassGroupId, DateOnly SessionDate, TimeOnly StartTime,
        Guid? TakenBy, DateTimeOffset TakenAt);

    private sealed record EntryRow(Guid StudentId, string Status, string Source);
}

internal sealed class AttendanceQueries(DbSession session, ITenantContext tenant, ISchoolScope scope, ICurrentUser user)
    : IAttendanceQueries
{
    public async Task<IReadOnlyList<ScheduleClassDto>> WeekAsync(DateOnly weekStart, CancellationToken ct)
    {
        // Regular active classes only: holding classes never appear in the schedule (task 042).
        var sql = $"""
            select cg.id, cg.name, p.full_name as teacher_name, cg.location, cg.capacity,
                   (select count(*) from enrollments e where e.tenant_id = cg.tenant_id and e.class_group_id = cg.id
                      and e.status = 'active')::int as active_enrollments,
                   exists (select 1 from enrollments e join students s on s.tenant_id = e.tenant_id and s.id = e.student_id
                           where e.tenant_id = cg.tenant_id and e.class_group_id = cg.id and e.status = 'active'
                             and s.special_attention) as has_special_attention
            from class_groups cg left join profiles p on p.user_id = cg.teacher_id
            where cg.tenant_id = @TenantId and cg.school_id = @SchoolId and cg.is_active and cg.holding_kind is null
              and {ClassScopeSql.VisibleClass}
            order by lower(cg.name);

            select s.class_group_id, s.weekday, s.start_time, s.end_time from class_schedules s
            join class_groups cg on cg.tenant_id = s.tenant_id and cg.id = s.class_group_id
            where s.tenant_id = @TenantId and cg.school_id = @SchoolId order by s.weekday, s.start_time;

            select e.class_group_id, l.name as level_name, count(*)::int as students
            from enrollments e join students st on st.tenant_id = e.tenant_id and st.id = e.student_id
            left join levels l on l.tenant_id = st.tenant_id and l.id = st.level_id
            where e.tenant_id = @TenantId and e.school_id = @SchoolId and e.status = 'active'
            group by e.class_group_id, l.name;

            select class_group_id, session_date, start_time from class_sessions
            where tenant_id = @TenantId and school_id = @SchoolId and session_date between @From and @To;
            """;
        var parameters = new DynamicParameters(ClassScopeSql.Parameters(tenant, scope, user));
        parameters.AddDynamicParams(new { From = weekStart, To = weekStart.AddDays(6) });

        await using var grid = await (await session.GetConnectionAsync(ct)).QueryMultipleAsync(new CommandDefinition(
            sql, parameters, session.Transaction, cancellationToken: ct));
        var classes = (await grid.ReadAsync<ClassRow>()).ToList();
        var schedules = (await grid.ReadAsync<ScheduleRow>()).ToLookup(s => s.ClassGroupId);
        var levels = (await grid.ReadAsync<LevelRow>()).ToLookup(l => l.ClassGroupId);
        var sessions = (await grid.ReadAsync<SessionRefRow>()).ToLookup(s => s.ClassGroupId);

        return classes.Select(c => new ScheduleClassDto(c.Id, c.Name, c.TeacherName, c.Location, c.Capacity, c.ActiveEnrollments,
            c.HasSpecialAttention,
            schedules[c.Id].Select(s => new ScheduleDto(s.Weekday, s.StartTime, s.EndTime)).ToList(),
            levels[c.Id].ToDictionary(l => l.LevelName ?? string.Empty, l => l.Students),
            sessions[c.Id].Select(s => new SessionRefDto(s.SessionDate, s.StartTime)).ToList())).ToList();
    }

    public async Task<IReadOnlyList<RosterEntryDto>> RosterAsync(Guid classGroupId, Guid? sessionId, CancellationToken ct)
    {
        // Enrolled now, plus anyone recorded in this lesson (who may have left the class since).
        var rows = await (await session.GetConnectionAsync(ct)).QueryAsync<RosterEntryDto>(new CommandDefinition("""
            select st.id as student_id, st.full_name, l.name as level_name, st.special_attention, a.status, a.source
            from students st
            left join levels l on l.tenant_id = st.tenant_id and l.id = st.level_id
            left join attendances a on a.tenant_id = st.tenant_id and a.student_id = st.id and a.session_id = @SessionId
            where st.tenant_id = @TenantId
              and (exists (select 1 from enrollments e where e.tenant_id = st.tenant_id and e.student_id = st.id
                             and e.class_group_id = @ClassGroupId and e.status = 'active')
                   or a.student_id is not null)
            order by lower(st.full_name);
            """, new { tenant.TenantId, ClassGroupId = classGroupId, SessionId = sessionId }, session.Transaction,
            cancellationToken: ct));
        return rows.ToList();
    }

    public async Task<AttendanceReportDto> ReportAsync(DateOnly from, DateOnly to, Guid? classGroupId, CancellationToken ct)
    {
        var sql = $"""
            select a.student_id, st.full_name, cg.id as class_group_id, cg.name as class_name, cs.session_date, cs.start_time,
                   a.status
            from attendances a
            join class_sessions cs on cs.tenant_id = a.tenant_id and cs.id = a.session_id
            join class_groups cg on cg.tenant_id = cs.tenant_id and cg.id = cs.class_group_id
            join students st on st.tenant_id = a.tenant_id and st.id = a.student_id
            where a.tenant_id = @TenantId and cs.school_id = @SchoolId and cs.session_date between @From and @To
              and (cast(@ClassGroupId as uuid) is null or cg.id = @ClassGroupId)
              and {ClassScopeSql.VisibleClass}
            order by cs.session_date, cs.start_time;
            """;
        var parameters = new DynamicParameters(ClassScopeSql.Parameters(tenant, scope, user));
        parameters.AddDynamicParams(new { From = from, To = to, ClassGroupId = classGroupId });
        var rows = (await (await session.GetConnectionAsync(ct)).QueryAsync<ReportRow>(new CommandDefinition(
            sql, parameters, session.Transaction, cancellationToken: ct))).ToList();

        var students = rows
            .GroupBy(r => (r.StudentId, r.ClassGroupId))
            .Select(g =>
            {
                var list = g.ToList();
                var present = list.Count(r => r.Status == "present");
                var streak = 0;
                for (var i = list.Count - 1; i >= 0 && list[i].Status == "absent"; i--) streak++;
                return new StudentAttendanceDto(g.Key.StudentId, list[0].FullName, list[0].ClassName, list.Count, present,
                    list.Count - present, list.Count == 0 ? null : (double)present / list.Count, streak);
            })
            .OrderBy(s => s.ClassName).ThenBy(s => s.FullName)
            .ToList();

        var classes = rows
            .GroupBy(r => r.ClassGroupId)
            .Select(g => new ClassAttendanceDto(g.Key, g.First().ClassName,
                g.Select(r => (r.SessionDate, r.StartTime)).Distinct().Count(),
                (double)g.Count(r => r.Status == "present") / g.Count()))
            .OrderBy(c => c.ClassName)
            .ToList();

        return new AttendanceReportDto(from, to, classes, students);
    }

    private sealed record ClassRow(Guid Id, string Name, string? TeacherName, string? Location, int? Capacity,
        int ActiveEnrollments, bool HasSpecialAttention);

    private sealed record ScheduleRow(Guid ClassGroupId, short Weekday, TimeOnly StartTime, TimeOnly EndTime);

    private sealed record LevelRow(Guid ClassGroupId, string? LevelName, int Students);

    private sealed record SessionRefRow(Guid ClassGroupId, DateOnly SessionDate, TimeOnly StartTime);

    private sealed record ReportRow(Guid StudentId, string FullName, Guid ClassGroupId, string ClassName, DateOnly SessionDate,
        TimeOnly StartTime, string Status);
}
