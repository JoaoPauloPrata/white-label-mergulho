using AzuliaWhiteLabel.Application.Common.Interfaces;
using AzuliaWhiteLabel.Application.Reports;
using AzuliaWhiteLabel.Infrastructure.Persistence.Classes;
using Dapper;

namespace AzuliaWhiteLabel.Infrastructure.Persistence.Reports;

/// <summary>
/// Students in scope: of the active school, and for who does not see every class, with an enrollment (any status for
/// history reports) in a visible class.
/// </summary>
internal sealed class ReportQueries(DbSession session, ITenantContext tenant, ISchoolScope scope, ICurrentUser user) : IReportQueries
{
    private static readonly string InScope = $"""
        st.tenant_id = @TenantId and st.school_id = @SchoolId
        and (@SeesAll or exists (select 1 from enrollments e join class_groups cg on cg.tenant_id = e.tenant_id and cg.id = e.class_group_id
                                 where e.tenant_id = st.tenant_id and e.student_id = st.id and {ClassScopeSql.VisibleClass}))
        """;

    private DynamicParameters Parameters(object extra)
    {
        var parameters = new DynamicParameters(ClassScopeSql.Parameters(tenant, scope, user));
        parameters.AddDynamicParams(extra);
        return parameters;
    }

    public async Task<IReadOnlyList<ProgressionRow>> ProgressionsAsync(DateOnly from, DateOnly to, CancellationToken ct)
        => (await (await session.GetConnectionAsync(ct)).QueryAsync<ProgressionRow>(new CommandDefinition($"""
            select st.full_name as student_name, fl.name as from_level, tl.name as to_level, h.changed_at, p.full_name as changed_by
            from student_level_history h
            join students st on st.tenant_id = h.tenant_id and st.id = h.student_id
            left join levels fl on fl.tenant_id = h.tenant_id and fl.id = h.from_level_id
            left join levels tl on tl.tenant_id = h.tenant_id and tl.id = h.to_level_id
            left join profiles p on p.user_id = h.changed_by
            where {InScope} and (h.changed_at at time zone 'America/Sao_Paulo')::date between @From and @To
            order by h.changed_at;
            """, Parameters(new { From = from, To = to }), session.Transaction, cancellationToken: ct))).ToList();

    public async Task<IReadOnlyList<ActiveStudentRow>> ActiveStudentsAsync(CancellationToken ct)
        => (await (await session.GetConnectionAsync(ct)).QueryAsync<ActiveStudentRow>(new CommandDefinition($"""
            select st.full_name, st.birth_date, l.name as level_name,
                   (select string_agg(cg.name, ', ' order by cg.name) from enrollments e
                    join class_groups cg on cg.tenant_id = e.tenant_id and cg.id = e.class_group_id
                    where e.tenant_id = st.tenant_id and e.student_id = st.id and e.status = 'active') as classes
            from students st left join levels l on l.tenant_id = st.tenant_id and l.id = st.level_id
            where {InScope} and st.is_active
            order by lower(st.full_name);
            """, Parameters(new { }), session.Transaction, cancellationToken: ct))).ToList();

    public async Task<IReadOnlyList<InactiveStudentRow>> InactiveStudentsAsync(DateOnly from, DateOnly to, CancellationToken ct)
        => (await (await session.GetConnectionAsync(ct)).QueryAsync<InactiveStudentRow>(new CommandDefinition($"""
            select st.full_name, st.birth_date, l.name as level_name, st.inactive_since,
                   (select cg.name from enrollments e join class_groups cg on cg.tenant_id = e.tenant_id and cg.id = e.class_group_id
                    where e.tenant_id = st.tenant_id and e.student_id = st.id and cg.holding_kind is null
                    order by e.started_at desc limit 1) as last_class
            from students st left join levels l on l.tenant_id = st.tenant_id and l.id = st.level_id
            where {InScope} and not st.is_active
              and (st.inactive_since at time zone 'America/Sao_Paulo')::date between @From and @To
            order by st.inactive_since desc;
            """, Parameters(new { From = from, To = to }), session.Transaction, cancellationToken: ct))).ToList();
}
