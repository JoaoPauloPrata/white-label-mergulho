using AzuliaWhiteLabel.Application.Notifications;
using Dapper;

namespace AzuliaWhiteLabel.Infrastructure.Persistence.Notifications;

/// <summary>
/// Platform job across tenants: every statement joins by <c>tenant_id</c> and notifies only members of the school the
/// data belongs to. Recipients are the active managers and coordinators of the school.
/// </summary>
internal sealed class AlertGenerator(DbSession session) : IAlertGenerator
{
    // Inserts one notification per manager/coordinator of each (tenant_id, school_id) row of "alerts", unless the
    // school turned the type off. Columns expected in "alerts": tenant_id, school_id, data (jsonb), dedup (text).
    private static string Insert(string type, string alerts) => $"""
        with alerts as ({alerts})
        insert into notifications (id, tenant_id, school_id, user_id, type, data, dedup_key, created_at)
        select gen_random_uuid(), a.tenant_id, a.school_id, m.user_id, '{type}', a.data, a.dedup, @Now
        from alerts a
        join school_members m on m.tenant_id = a.tenant_id and m.school_id = a.school_id and m.is_active
             and m.role in ('manager', 'coordinator')
        join schools s on s.tenant_id = a.tenant_id and s.id = a.school_id and s.status = 'active'
        left join school_settings ss on ss.tenant_id = a.tenant_id and ss.school_id = a.school_id
        where coalesce(ss.notification_preferences ->> '{type}', 'true') <> 'false'
        on conflict do nothing;
        """;

    private static readonly (string Type, string Alerts)[] Alerts =
    [
        ("consecutiveAbsences", """
            select r.tenant_id, r.school_id, jsonb_build_object('studentId', r.student_id::text, 'name', st.full_name, 'count', '3') as data,
                   'absences:' || r.student_id || ':' || max(r.session_date) as dedup
            from (select a.tenant_id, cs.school_id, a.student_id, a.status, cs.session_date,
                         row_number() over (partition by a.tenant_id, a.student_id order by cs.session_date desc, cs.start_time desc) as rn
                  from attendances a join class_sessions cs on cs.tenant_id = a.tenant_id and cs.id = a.session_id) r
            join students st on st.tenant_id = r.tenant_id and st.id = r.student_id and st.is_active
            where r.rn <= 3
            group by r.tenant_id, r.school_id, r.student_id, st.full_name
            having count(*) = 3 and bool_and(r.status = 'absent') and max(r.session_date) >= @Today - 7
            """),
        ("lowAttendance", """
            select cs.tenant_id, cs.school_id,
                   jsonb_build_object('studentId', a.student_id::text, 'name', st.full_name,
                                      'rate', round(100.0 * count(*) filter (where a.status = 'present') / count(*))::text) as data,
                   'low:' || a.student_id || ':' || to_char(@Today, 'IYYY-IW') as dedup
            from attendances a
            join class_sessions cs on cs.tenant_id = a.tenant_id and cs.id = a.session_id
            join students st on st.tenant_id = a.tenant_id and st.id = a.student_id and st.is_active
            where cs.session_date between @Today - 30 and @Today
            group by cs.tenant_id, cs.school_id, a.student_id, st.full_name
            having count(*) >= 4 and count(*) filter (where a.status = 'present') < 0.6 * count(*)
            """),
        ("studentsAwaitingAllocation", """
            select cg.tenant_id, cg.school_id, jsonb_build_object('count', count(*)::text) as data,
                   'awaiting:' || @Today as dedup
            from enrollments e join class_groups cg on cg.tenant_id = e.tenant_id and cg.id = e.class_group_id
            where e.status = 'active' and cg.holding_kind = 'pending_distribution'
            group by cg.tenant_id, cg.school_id
            """),
        ("renewalDue", """
            select e.tenant_id, e.school_id,
                   jsonb_build_object('studentId', st.id::text, 'name', st.full_name, 'days', (e.renewal_date - @Today)::text) as data,
                   'renewal:' || e.id || ':' || e.renewal_date as dedup
            from enrollments e
            join students st on st.tenant_id = e.tenant_id and st.id = e.student_id and st.is_active
            left join school_settings ss on ss.tenant_id = e.tenant_id and ss.school_id = e.school_id
            where e.status = 'active' and e.renewal_date between @Today and @Today + coalesce(ss.renewal_warning_days, 10)
            """),
        ("evaluationPeriodStarting", """
            select tenant_id, school_id, jsonb_build_object('name', name) as data, 'period-start:' || id as dedup
            from evaluation_periods where is_active and start_date between @Today - 1 and @Today
            """),
        ("evaluationPeriodEnding", """
            select tenant_id, school_id, jsonb_build_object('name', name) as data, 'period-end:' || id as dedup
            from evaluation_periods where is_active and end_date between @Today and @Today + 7
            """),
        ("evaluationsMissing", """
            select p.tenant_id, p.school_id, jsonb_build_object('count', count(distinct st.id)::text) as data,
                   'missing:' || p.id || ':' || @Today as dedup
            from evaluation_periods p
            join students st on st.tenant_id = p.tenant_id and st.school_id = p.school_id and st.is_active
            join enrollments e on e.tenant_id = st.tenant_id and e.student_id = st.id and e.status = 'active'
            join class_groups cg on cg.tenant_id = e.tenant_id and cg.id = e.class_group_id and cg.holding_kind is null
            where p.is_active and p.end_date between @Today and @Today + 7
              and not exists (select 1 from evaluations ev where ev.tenant_id = p.tenant_id and ev.period_id = p.id
                                and ev.student_id = st.id and ev.status in ('submitted', 'approved', 'completed'))
            group by p.tenant_id, p.school_id, p.id
            """)
    ];

    public async Task<IReadOnlyDictionary<string, int>> GenerateAsync(DateOnly today, DateTimeOffset now, CancellationToken ct)
    {
        var connection = await session.GetConnectionAsync(ct);
        var created = new Dictionary<string, int>();
        foreach (var (type, alerts) in Alerts)
            created[type] = await connection.ExecuteAsync(new CommandDefinition(Insert(type, alerts),
                new { Today = today, Now = now }, session.Transaction, cancellationToken: ct));
        return created;
    }
}
