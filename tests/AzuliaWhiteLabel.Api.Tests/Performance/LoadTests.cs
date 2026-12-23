using System.Diagnostics;
using AzuliaWhiteLabel.Api.Access;
using AzuliaWhiteLabel.Api.Tests.Infrastructure;
using AzuliaWhiteLabel.Domain.Access;
using Npgsql;
using Xunit.Abstractions;

namespace AzuliaWhiteLabel.Api.Tests.Performance;

/// <summary>
/// Volume of a large client (task 131): 20 schools, 5,000 students, 300 classes, one semester of lessons with attendance,
/// evaluations and wall posts. Every main screen must answer in less than 1 s (median of 5 warm calls).
/// Run on demand, not in CI (timings on shared runners are noise): <c>dotnet test --filter Category=Load</c>.
/// </summary>
[Collection(PostgresCollection.Name)]
[Trait("Category", "Load")]
public sealed class LoadTests(PostgresFixture postgres, ITestOutputHelper output) : IAsyncLifetime
{
    private const int Schools = 20;
    private const int ClassesPerSchool = 15;
    private const int StudentsPerSchool = 250;
    private static readonly TimeSpan Budget = TimeSpan.FromSeconds(1);

    // Today in the seed: lessons run from 26 weeks back to the last Friday.
    private static readonly DateOnly Monday = new(2026, 12, 21);

    private ApiFactory _factory = null!;

    public Task InitializeAsync()
    {
        _factory = new ApiFactory(postgres);
        return Task.CompletedTask;
    }

    [Fact]
    public async Task Main_screens_answer_within_one_second_for_a_large_client()
    {
        var tenant = await TenantSeeder.CreateAsync(_factory.Services, "Rede Grande");
        var schools = new List<Guid>();
        for (var i = 0; i < Schools; i++)
            schools.Add((await AccessSeeder.CreateSchoolAsync(_factory.Services, tenant.Id, $"Unidade {i + 1:00}")).Id);

        var (admin, manager, teacher) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        await AccessSeeder.MakeTenantAdminAsync(_factory.Services, tenant.Id, admin);
        await AccessSeeder.AddToSchoolAsync(_factory.Services, tenant.Id, manager, schools[0], SchoolRole.Manager, seesAllClasses: true);
        await AccessSeeder.AddToSchoolAsync(_factory.Services, tenant.Id, teacher, schools[0], SchoolRole.Teacher);

        var seeding = Stopwatch.StartNew();
        await SeedVolumeAsync(tenant.Id, schools, manager, teacher);
        output.WriteLine($"Seed: {seeding.Elapsed.TotalSeconds:0.0} s");

        var (classId, sessionDate, sessionStart, studentId, periodId) = await SampleAsync(tenant.Id, schools[0]);
        var host = tenant.Hosts[0].Value;
        var range = "from=2026-07-01&to=2026-12-31";

        (string Name, HttpClient Client, string Path)[] screens =
        [
            ("Alunos (gestor)", Client(host, manager, schools[0]), "/api/students?page=1&pageSize=25"),
            ("Alunos, busca (gestor)", Client(host, manager, schools[0]), "/api/students?search=silva&page=1&pageSize=25"),
            ("Alunos (professor)", Client(host, teacher, schools[0]), "/api/students?page=1&pageSize=25"),
            ("Perfil do aluno", Client(host, manager, schools[0]), $"/api/students/{studentId}"),
            ("Histórico do aluno", Client(host, manager, schools[0]), $"/api/students/{studentId}/history"),
            ("Turmas", Client(host, manager, schools[0]), "/api/classes"),
            ("Agenda da semana", Client(host, manager, schools[0]), $"/api/schedule?week={Monday:yyyy-MM-dd}"),
            ("Agenda (professor)", Client(host, teacher, schools[0]), $"/api/schedule?week={Monday:yyyy-MM-dd}"),
            ("Chamada", Client(host, manager, schools[0]),
                $"/api/classes/{classId}/attendance?date={sessionDate:yyyy-MM-dd}&start={sessionStart:HH\\:mm}"),
            ("Relatório de frequência", Client(host, manager, schools[0]), $"/api/reports/attendance?{range}"),
            ("Avaliações do período", Client(host, manager, schools[0]), $"/api/evaluations?periodId={periodId}"),
            ("Painel da escola", Client(host, manager, schools[0]), $"/api/dashboard/school?{range}"),
            ("Painel da rede", Client(host, admin, schools[0]), $"/api/dashboard/network?{range}"),
            ("Mural", Client(host, manager, schools[0]), "/api/wall?month=2026-12-01"),
        ];

        var failures = new List<string>();
        output.WriteLine("| Tela | Mediana | Máximo |");
        output.WriteLine("|---|---|---|");
        foreach (var (name, client, path) in screens)
        {
            var warm = await client.GetAsync(path);
            Assert.True(warm.IsSuccessStatusCode, $"{name}: {(int)warm.StatusCode} {await warm.Content.ReadAsStringAsync()}");

            var times = new List<TimeSpan>();
            for (var i = 0; i < 5; i++)
            {
                var watch = Stopwatch.StartNew();
                (await client.GetAsync(path)).EnsureSuccessStatusCode();
                times.Add(watch.Elapsed);
            }

            var median = times.Order().ElementAt(times.Count / 2);
            output.WriteLine($"| {name} | {median.TotalMilliseconds:0} ms | {times.Max().TotalMilliseconds:0} ms |");
            if (median > Budget) failures.Add($"{name}: {median.TotalMilliseconds:0} ms");
        }

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    /// <summary>Bulk volume straight in SQL (the API would take minutes); same shape the API writes.</summary>
    private async Task SeedVolumeAsync(Guid tenantId, List<Guid> schools, Guid manager, Guid teacher)
    {
        const string sql = """
            insert into levels (id, tenant_id, name, order_index, is_active, created_at, updated_at)
            select gen_random_uuid(), @T, 'Nível ' || n, n, true, now(), now() from generate_series(1, 8) n;

            insert into class_groups (id, tenant_id, school_id, name, level_id, teacher_id, capacity, is_active, created_at, updated_at)
            select gen_random_uuid(), @T, s.id, 'Turma ' || c, (select id from levels where tenant_id = @T and order_index = 1 + c % 8),
                   case when s.ord = 1 and c <= 3 then @Teacher end, 20, true, now(), now()
            from unnest(@Schools) with ordinality s(id, ord), generate_series(1, @Classes) c;

            -- Two lessons a week per class.
            insert into class_schedules (tenant_id, class_group_id, weekday, start_time, end_time)
            select @T, cg.id, d.weekday, make_time(7 + (row_number() over (partition by cg.school_id order by cg.id))::int % 12, 0, 0),
                   make_time(8 + (row_number() over (partition by cg.school_id order by cg.id))::int % 12, 0, 0)
            from class_groups cg
            cross join lateral (values (1 + abs(hashtext(cg.id::text)) % 5), (1 + (abs(hashtext(cg.id::text)) + 2) % 5)) d(weekday)
            where cg.tenant_id = @T and cg.holding_kind is null;

            insert into students (id, tenant_id, school_id, full_name, birth_date, level_id, guardian_name, is_active, created_at, updated_at)
            select gen_random_uuid(), @T, s.id,
                   (array['Ana','Bruno','Carla','Diego','Elisa','Fábio','Gabi','Hugo','Iara','João'])[1 + n % 10] || ' ' ||
                   (array['Silva','Souza','Costa','Lima','Rocha','Alves','Nunes','Prado'])[1 + (n / 10) % 8] || ' ' || n,
                   date '2012-01-01' + n % 2000, (select id from levels where tenant_id = @T and order_index = 1 + n % 8),
                   'Responsável ' || n, true, now() - (n % 365) * interval '1 day', now()
            from unnest(@Schools) s(id), generate_series(1, @Students) n;

            insert into enrollments (id, tenant_id, school_id, student_id, class_group_id, status, started_at, renewal_date)
            select gen_random_uuid(), @T, st.school_id, st.id, cg.id, 'active', now() - interval '200 days', date '2027-02-01'
            from (select st.*, row_number() over (partition by st.school_id order by st.id) as rn
                  from students st where st.tenant_id = @T) st
            join (select cg.*, row_number() over (partition by cg.school_id order by cg.id) as rn
                  from class_groups cg where cg.tenant_id = @T and cg.holding_kind is null) cg
              on cg.school_id = st.school_id and cg.rn = 1 + st.rn % @Classes;

            -- One semester of lessons, every one with attendance taken.
            insert into class_sessions (id, tenant_id, school_id, class_group_id, session_date, start_time, taken_by, taken_at)
            select gen_random_uuid(), @T, cg.school_id, cg.id, d::date, sc.start_time, @Manager, d + sc.start_time
            from class_groups cg
            join class_schedules sc on sc.tenant_id = cg.tenant_id and sc.class_group_id = cg.id
            cross join generate_series(@Monday::date - 182, @Monday::date - 1, interval '1 day') d
            where cg.tenant_id = @T and extract(isodow from d) = sc.weekday;

            insert into attendances (tenant_id, session_id, student_id, status, source, recorded_at)
            select @T, cs.id, e.student_id, case when abs(hashtext(cs.id::text || e.student_id::text)) % 5 = 0 then 'absent' else 'present' end,
                   'manual', cs.taken_at
            from class_sessions cs
            join enrollments e on e.tenant_id = cs.tenant_id and e.class_group_id = cs.class_group_id and e.status = 'active'
            where cs.tenant_id = @T;

            insert into evaluation_periods (id, tenant_id, school_id, name, start_date, end_date, is_active, created_at)
            select gen_random_uuid(), @T, s.id, '2º semestre', date '2026-07-01', date '2026-12-31', true, now()
            from unnest(@Schools) s(id);

            -- Three of five students already evaluated in the active period.
            insert into evaluations (id, tenant_id, school_id, period_id, student_id, level_id, class_group_id, evaluator_id, status,
                                     scores, model, lessons, attended, attendance_points, total_points, max_points, percent, phase,
                                     submitted_at, created_at, updated_at)
            select gen_random_uuid(), @T, st.school_id, p.id, st.id, st.level_id, e.class_group_id, @Manager,
                   (array['draft','submitted','approved'])[1 + abs(hashtext(st.id::text)) % 3], '{}', '{}', 50, 40, 8, 70, 100, 70,
                   1 + abs(hashtext(st.id::text)) % 3, now(), now(), now()
            from students st
            join evaluation_periods p on p.tenant_id = st.tenant_id and p.school_id = st.school_id and p.is_active
            join enrollments e on e.tenant_id = st.tenant_id and e.student_id = st.id and e.status = 'active'
            where st.tenant_id = @T and abs(hashtext(st.id::text)) % 5 < 3;

            insert into wall_posts (id, tenant_id, school_id, author_id, content, created_at, updated_at)
            select gen_random_uuid(), @T, s.id, @Manager, 'Recado ' || n, timestamptz '2026-12-01' + n * interval '10 hours', now()
            from unnest(@Schools) s(id), generate_series(1, 40) n;

            analyze;
            """;

        await using var connection = new NpgsqlConnection(postgres.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection) { CommandTimeout = 600 };
        command.Parameters.AddWithValue("T", tenantId);
        command.Parameters.AddWithValue("Schools", schools.ToArray());
        command.Parameters.AddWithValue("Classes", ClassesPerSchool);
        command.Parameters.AddWithValue("Students", StudentsPerSchool);
        command.Parameters.AddWithValue("Manager", manager);
        command.Parameters.AddWithValue("Teacher", teacher);
        command.Parameters.AddWithValue("Monday", Monday);
        await command.ExecuteNonQueryAsync();

        await using var counts = new NpgsqlCommand("""
            select (select count(*) from students where tenant_id = @T), (select count(*) from class_sessions where tenant_id = @T),
                   (select count(*) from attendances where tenant_id = @T), (select count(*) from evaluations where tenant_id = @T)
            """, connection);
        counts.Parameters.AddWithValue("T", tenantId);
        await using var reader = await counts.ExecuteReaderAsync();
        await reader.ReadAsync();
        output.WriteLine($"Volume: {reader.GetInt64(0)} alunos, {reader.GetInt64(1)} aulas, {reader.GetInt64(2)} presenças, " +
                         $"{reader.GetInt64(3)} avaliações");
    }

    private async Task<(Guid ClassId, DateOnly Date, TimeOnly Start, Guid StudentId, Guid PeriodId)> SampleAsync(Guid tenantId, Guid schoolId)
    {
        await using var connection = new NpgsqlConnection(postgres.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("""
            select cs.class_group_id, cs.session_date, cs.start_time,
                   (select e.student_id from enrollments e where e.tenant_id = cs.tenant_id and e.class_group_id = cs.class_group_id limit 1),
                   (select p.id from evaluation_periods p where p.tenant_id = cs.tenant_id and p.school_id = cs.school_id and p.is_active)
            from class_sessions cs where cs.tenant_id = @T and cs.school_id = @S order by cs.session_date desc limit 1
            """, connection);
        command.Parameters.AddWithValue("T", tenantId);
        command.Parameters.AddWithValue("S", schoolId);
        await using var reader = await command.ExecuteReaderAsync();
        await reader.ReadAsync();
        return (reader.GetGuid(0), DateOnly.FromDateTime(reader.GetDateTime(1)), TimeOnly.FromTimeSpan(reader.GetTimeSpan(2)),
            reader.GetGuid(3), reader.GetGuid(4));
    }

    private HttpClient Client(string host, Guid userId, Guid schoolId)
    {
        var client = _factory.ClientFor(host, userId);
        client.DefaultRequestHeaders.Add(AccessPolicyExtensions.SchoolHeader, schoolId.ToString());
        return client;
    }

    public async Task DisposeAsync() => await _factory.DisposeAsync();
}
