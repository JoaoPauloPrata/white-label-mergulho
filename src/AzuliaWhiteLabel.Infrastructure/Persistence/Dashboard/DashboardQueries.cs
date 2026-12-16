using AzuliaWhiteLabel.Application.Common.Interfaces;
using AzuliaWhiteLabel.Application.Dashboard;
using AzuliaWhiteLabel.Infrastructure.Persistence.Classes;
using Dapper;

namespace AzuliaWhiteLabel.Infrastructure.Persistence.Dashboard;

/// <summary>
/// Aggregates computed by the database in one round trip per dashboard (DES-08). The school view filters every
/// number by the class visibility of the user, so a coordinator never sees a class it does not supervise.
/// </summary>
internal sealed class DashboardQueries(DbSession session, ITenantContext tenant, ISchoolScope scope, ICurrentUser user)
    : IDashboardQueries
{
    public async Task<SchoolDashboardDto> SchoolAsync(DateOnly from, DateOnly to, DateOnly today, bool includeTeachers,
        CancellationToken ct)
    {
        // Visible classes (vc) and their active students (vs), repeated as CTEs in each statement.
        var scopeCte = $"""
            with vc as (
              select cg.id, cg.name, cg.capacity, cg.teacher_id from class_groups cg
              where cg.tenant_id = @TenantId and cg.school_id = @SchoolId and cg.is_active and cg.holding_kind is null
                and {ClassScopeSql.VisibleClass}),
            vs as (
              select distinct st.id, st.full_name, st.level_id, st.created_at
              from students st join enrollments e on e.tenant_id = st.tenant_id and e.student_id = st.id and e.status = 'active'
              where st.tenant_id = @TenantId and st.school_id = @SchoolId and st.is_active
                and (@SeesAll or e.class_group_id in (select id from vc)))
            """;
        var sql = """
{Scope}
select (select count(*) from vs)::int as active_students,
                   (select count(*) from vc)::int as classes,
                   (select coalesce(sum(capacity), 0) from vc)::int as capacity,
                   (select count(*) from enrollments e where e.tenant_id = @TenantId and e.status = 'active'
                      and e.class_group_id in (select id from vc))::int as occupied,
                   (select count(*) from enrollments e where e.tenant_id = @TenantId and e.status = 'active'
                      and e.class_group_id in (select id from vc) and e.renewal_date between @Today and @Today + coalesce((select renewal_warning_days from school_settings where tenant_id = @TenantId and school_id = @SchoolId), 10))::int as renewals_soon;

{Scope}
select id, name, start_date, end_date from evaluation_periods
            where tenant_id = @TenantId and school_id = @SchoolId and is_active;

{Scope}
select coalesce(ev.status, 'not_evaluated') as key, count(*)::int as value
            from vs left join evaluations ev on ev.tenant_id = @TenantId and ev.student_id = vs.id
              and ev.period_id = (select id from evaluation_periods where tenant_id = @TenantId and school_id = @SchoolId and is_active)
            group by 1;

{Scope}
select coalesce(l.name, '') as key, count(*)::int as value
            from vs left join levels l on l.tenant_id = @TenantId and l.id = vs.level_id group by 1;

{Scope}
select ev.phase::text as key, count(*)::int as value
            from evaluations ev join vs on vs.id = ev.student_id
            where ev.tenant_id = @TenantId and ev.status in ('approved', 'completed')
              and ev.period_id = (select id from evaluation_periods where tenant_id = @TenantId and school_id = @SchoolId and is_active)
            group by 1;

{Scope}
select vc.id, vc.name, vc.capacity,
                   (select count(*) from enrollments e where e.tenant_id = @TenantId and e.class_group_id = vc.id and e.status = 'active')::int as enrolled,
                   (select avg(case when a.status = 'present' then 1.0 else 0.0 end) from attendances a
                      join class_sessions cs on cs.tenant_id = a.tenant_id and cs.id = a.session_id
                     where cs.tenant_id = @TenantId and cs.class_group_id = vc.id and cs.session_date between @From and @To)::float8 as attendance_rate
            from vc order by vc.name;

{Scope}
select a.student_id, vs.full_name as name, count(*)::int as lessons,
                   (count(*) filter (where a.status = 'present'))::float8 / count(*) as rate
            from attendances a join class_sessions cs on cs.tenant_id = a.tenant_id and cs.id = a.session_id
            join vs on vs.id = a.student_id
            where a.tenant_id = @TenantId and cs.class_group_id in (select id from vc) and cs.session_date between @From and @To
            group by a.student_id, vs.full_name
            having count(*) >= 3 and count(*) filter (where a.status = 'present') < 0.6 * count(*)
            order by rate, name limit 50;

{Scope}
select to_char(created_at at time zone 'America/Sao_Paulo', 'YYYY-MM') as key, count(*)::int as value
            from students where tenant_id = @TenantId and school_id = @SchoolId
              and (created_at at time zone 'America/Sao_Paulo')::date between @From and @To
            group by 1 order by 1;
""".Replace("{Scope}", scopeCte);

        var teachersSql = """
            {Scope}
            select vc.teacher_id as user_id, coalesce(p.full_name, '') as name, count(distinct vc.id)::int as classes,
                   count(distinct e.student_id)::int as students,
                   (select avg(case when a.status = 'present' then 1.0 else 0.0 end) from attendances a
                      join class_sessions cs on cs.tenant_id = a.tenant_id and cs.id = a.session_id
                     where cs.tenant_id = @TenantId and cs.session_date between @From and @To
                       and cs.class_group_id in (select id from vc v2 where v2.teacher_id = vc.teacher_id))::float8 as attendance_rate,
                   (select count(*) from evaluations ev where ev.tenant_id = @TenantId and ev.evaluator_id = vc.teacher_id
                      and ev.status in ('submitted', 'approved', 'completed')
                      and ev.period_id = (select id from evaluation_periods where tenant_id = @TenantId and school_id = @SchoolId and is_active))::int
                      as evaluations_done,
                   count(distinct e.student_id)::int as evaluations_expected
            from vc left join profiles p on p.user_id = vc.teacher_id
            left join enrollments e on e.tenant_id = @TenantId and e.class_group_id = vc.id and e.status = 'active'
            where vc.teacher_id is not null
            group by vc.teacher_id, p.full_name order by name;
            """.Replace("{Scope}", scopeCte);

        var parameters = new DynamicParameters(ClassScopeSql.Parameters(tenant, scope, user));
        parameters.AddDynamicParams(new { From = from, To = to, Today = today });

        var connection = await session.GetConnectionAsync(ct);
        var tx = session.Transaction;

        await using var grid = await connection.QueryMultipleAsync(new CommandDefinition(sql, parameters, tx, cancellationToken: ct));
        var totals = await grid.ReadSingleAsync<Totals>();
        var period = await grid.ReadSingleOrDefaultAsync<PeriodRefDto>();
        var evaluations = (await grid.ReadAsync<Pair>()).ToDictionary(p => DbEnum.Camel(p.Key), p => p.Value);
        var byLevel = (await grid.ReadAsync<Pair>()).ToDictionary(p => p.Key, p => p.Value);
        var byPhase = (await grid.ReadAsync<Pair>()).ToDictionary(p => p.Key, p => p.Value);
        var classes = (await grid.ReadAsync<ClassIndicatorDto>()).ToList();
        var low = (await grid.ReadAsync<StudentAlertDto>()).ToList();
        var growth = (await grid.ReadAsync<Pair>()).ToDictionary(p => p.Key, p => p.Value);
        await grid.DisposeAsync();

        var teachers = includeTeachers
            ? (await connection.QueryAsync<TeacherIndicatorDto>(new CommandDefinition(teachersSql, parameters, tx, cancellationToken: ct))).ToList()
            : [];

        return new SchoolDashboardDto(totals.ActiveStudents, totals.Classes, totals.Capacity, totals.Occupied, totals.RenewalsSoon,
            period, evaluations, byLevel, byPhase, classes, low, teachers, growth);
    }

    public async Task<NetworkDashboardDto> NetworkAsync(DateOnly from, DateOnly to, CancellationToken ct)
    {
        const string sql = """
            select s.id, s.name, s.kind, s.status,
                   (select count(*) from students st where st.tenant_id = s.tenant_id and st.school_id = s.id and st.is_active)::int as active_students,
                   (select count(*) from class_groups cg where cg.tenant_id = s.tenant_id and cg.school_id = s.id
                      and cg.is_active and cg.holding_kind is null)::int as classes,
                   (select count(*) from evaluations ev join evaluation_periods p on p.tenant_id = ev.tenant_id and p.id = ev.period_id
                     where ev.tenant_id = s.tenant_id and ev.school_id = s.id and p.is_active
                       and ev.status in ('submitted', 'approved', 'completed'))::int as evaluations_done,
                   (select count(distinct st.id) from students st
                      join enrollments e on e.tenant_id = st.tenant_id and e.student_id = st.id and e.status = 'active'
                      join class_groups cg on cg.tenant_id = e.tenant_id and cg.id = e.class_group_id and cg.holding_kind is null
                     where st.tenant_id = s.tenant_id and st.school_id = s.id and st.is_active
                       and exists (select 1 from evaluation_periods p where p.tenant_id = s.tenant_id and p.school_id = s.id and p.is_active))::int
                     as evaluations_expected
            from schools s where s.tenant_id = @TenantId order by lower(s.name);

            select to_char(created_at at time zone 'America/Sao_Paulo', 'YYYY-MM') as key, count(*)::int as value
            from students where tenant_id = @TenantId and (created_at at time zone 'America/Sao_Paulo')::date between @From and @To
            group by 1 order by 1;
            """;
        await using var grid = await (await session.GetConnectionAsync(ct)).QueryMultipleAsync(new CommandDefinition(sql,
            new { tenant.TenantId, From = from, To = to }, session.Transaction, cancellationToken: ct));
        var schools = (await grid.ReadAsync<SchoolIndicatorDto>())
            .Select(s => s with { Kind = DbEnum.Camel(s.Kind), Status = DbEnum.Camel(s.Status) }).ToList();
        var growth = (await grid.ReadAsync<Pair>()).ToDictionary(p => p.Key, p => p.Value);

        // Totals are the sum of the schools, by construction (task 101).
        var active = schools.Where(s => s.Status == "active").ToList();
        var totals = new NetworkTotalsDto(active.Count, schools.Count(s => s.Kind == "licensed"),
            schools.Sum(s => s.ActiveStudents), schools.Sum(s => s.Classes), schools.Sum(s => s.EvaluationsDone),
            schools.Sum(s => s.EvaluationsExpected));
        return new NetworkDashboardDto(schools, totals, growth);
    }

    private sealed record Totals(int ActiveStudents, int Classes, int Capacity, int Occupied, int RenewalsSoon);

    private sealed record Pair(string Key, int Value);
}
