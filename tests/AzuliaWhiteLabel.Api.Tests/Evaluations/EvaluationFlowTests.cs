using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AzuliaWhiteLabel.Api.Access;
using AzuliaWhiteLabel.Api.Tests.Infrastructure;
using AzuliaWhiteLabel.Application.Evaluations;
using AzuliaWhiteLabel.Application.Students;
using AzuliaWhiteLabel.Domain.Access;

namespace AzuliaWhiteLabel.Api.Tests.Evaluations;

/// <summary>Evaluation sheet (071), approval flow (072) and level promotion (073).</summary>
[Collection(PostgresCollection.Name)]
public sealed class EvaluationFlowTests(PostgresFixture postgres) : IAsyncLifetime
{
    private ApiFactory _factory = null!;

    public Task InitializeAsync()
    {
        _factory = new ApiFactory(postgres);
        return Task.CompletedTask;
    }

    [Fact]
    public async Task Teacher_evaluates_own_student_once_and_management_approval_promotes()
    {
        var w = await WorldAsync();
        var teacher = w.Client(w.Teacher);

        var id = await IdAsync(await teacher.PostAsJsonAsync("/api/evaluations", new { studentId = w.Student }));
        await AssertCodeAsync(await teacher.PostAsJsonAsync("/api/evaluations", new { studentId = w.Student }), "Evaluation.AlreadyExists");

        var other = Guid.NewGuid();
        await AccessSeeder.AddToSchoolAsync(_factory.Services, w.TenantId, other, w.School, SchoolRole.Teacher);
        Assert.Equal(HttpStatusCode.NotFound, (await w.Client(other).GetAsync($"/api/evaluations/{id}")).StatusCode);

        var sheet = (await teacher.GetFromJsonAsync<EvaluationDto>($"/api/evaluations/{id}"))!;
        Assert.Equal(2, sheet.Competencies.Count);
        Assert.Equal((0, 0), (sheet.Lessons, sheet.AttendancePoints)); // no lessons recorded: zero is valid

        await AssertCodeAsync(await teacher.PostAsync($"/api/evaluations/{id}/submit", null), "Evaluation.Incomplete");
        Assert.Equal(HttpStatusCode.NoContent, (await teacher.PutAsJsonAsync($"/api/evaluations/{id}", new
        {
            competencyGrades = sheet.Competencies.ToDictionary(c => c.CompetencyId, _ => "DMB"),
            attitudeOptions = new[] { "S", "S" }, notes = "Ótima evolução"
        })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await teacher.PostAsync($"/api/evaluations/{id}/submit", null)).StatusCode);

        // Teachers do not approve unless the school allows it.
        await AssertCodeAsync(await teacher.PostAsJsonAsync($"/api/evaluations/{id}/approve", new { }), "Evaluation.CannotApprove");
        await AssertCodeAsync(await w.Client(w.Manager).PostAsJsonAsync($"/api/evaluations/{id}/reject", new { reason = " " }),
            "Evaluation.ReasonRequired");
        Assert.Equal(HttpStatusCode.NoContent,
            (await w.Client(w.Manager).PostAsJsonAsync($"/api/evaluations/{id}/approve", new { })).StatusCode);

        var result = (await teacher.GetFromJsonAsync<EvaluationDto>($"/api/evaluations/{id}"))!;
        // 2 × 4 + 0 + 2 × 10 = 28 of 2 × 4 + 20 + 20 = 48 → 58% → phase 1: no promotion.
        Assert.Equal(("completed", 28, 48, 58, 1), (result.Status, result.TotalPoints, result.MaxPoints, result.Percent, result.Phase));
        var student = (await w.Client(w.Manager).GetFromJsonAsync<StudentProfileDto>($"/api/students/{w.Student}"))!;
        Assert.Equal(w.FirstLevel, student.LevelId);
    }

    [Fact]
    public async Task Top_phase_promotes_now_with_management_or_waits_after_self_approval()
    {
        var w = await WorldAsync();
        await w.Client(w.Manager).PutAsJsonAsync("/api/school/settings", new { teacherCanApproveEvaluations = true });
        await RecordLessonsAsync(w);

        var teacher = w.Client(w.Teacher);
        var id = await IdAsync(await teacher.PostAsJsonAsync("/api/evaluations", new { studentId = w.Student }));
        var sheet = (await teacher.GetFromJsonAsync<EvaluationDto>($"/api/evaluations/{id}"))!;
        await teacher.PutAsJsonAsync($"/api/evaluations/{id}", new
        {
            competencyGrades = sheet.Competencies.ToDictionary(c => c.CompetencyId, _ => "DMB"),
            attitudeOptions = new[] { "S", "S" }
        });
        await teacher.PostAsync($"/api/evaluations/{id}/submit", null);
        Assert.Equal(HttpStatusCode.NoContent, (await teacher.PostAsJsonAsync($"/api/evaluations/{id}/approve", new { })).StatusCode);

        var pending = (await teacher.GetFromJsonAsync<EvaluationDto>($"/api/evaluations/{id}"))!;
        Assert.Equal(("approved", true, 100, 3), (pending.Status, pending.PendingPromotion, pending.Percent, pending.Phase));
        Assert.Equal(HttpStatusCode.Forbidden,
            (await teacher.PostAsJsonAsync($"/api/evaluations/{id}/promotion", new { promote = true })).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent,
            (await w.Client(w.Manager).PostAsJsonAsync($"/api/evaluations/{id}/promotion", new { promote = true })).StatusCode);
        var student = (await w.Client(w.Manager).GetFromJsonAsync<StudentProfileDto>($"/api/students/{w.Student}"))!;
        Assert.Equal(w.SecondLevel, student.LevelId);

        var list = (await teacher.GetFromJsonAsync<List<EvaluationListItemDto>>("/api/evaluations"))!;
        Assert.Equal("completed", list.Single().Status);
    }

    [Fact]
    public async Task Evaluation_pdf_uses_the_tenant_template_and_opens_only_by_temporary_link_on_the_own_host()
    {
        var w = await WorldAsync();
        var teacher = w.Client(w.Teacher);
        var id = await IdAsync(await teacher.PostAsJsonAsync("/api/evaluations", new { studentId = w.Student }));
        var sheet = (await teacher.GetFromJsonAsync<EvaluationDto>($"/api/evaluations/{id}"))!;
        await teacher.PutAsJsonAsync($"/api/evaluations/{id}", new
        {
            competencyGrades = sheet.Competencies.ToDictionary(c => c.CompetencyId, _ => "DB"), attitudeOptions = new[] { "AV", "S" }
        });

        // Drafts have no PDF.
        await AssertCodeAsync(await teacher.PostAsync($"/api/evaluations/{id}/pdf", null), "Evaluation.InvalidTransition");
        await teacher.PostAsync($"/api/evaluations/{id}/submit", null);

        var admin = Guid.NewGuid();
        await AccessSeeder.MakeTenantAdminAsync(_factory.Services, w.TenantId, admin);
        var adminClient = w.Client(admin);
        Assert.Equal(HttpStatusCode.NoContent, (await adminClient.PutAsJsonAsync("/api/document-templates/evaluation",
            new { title = "Boletim de {terms:student}", footer = "Rede Azul", signatureName = "Coordenação", showLogo = true })).StatusCode);
        var preview = await adminClient.GetAsync("/api/document-templates/evaluation/preview");
        Assert.Equal("application/pdf", preview.Content.Headers.ContentType?.MediaType);

        var link = await (await teacher.PostAsync($"/api/evaluations/{id}/pdf", null)).Content.ReadFromJsonAsync<JsonElement>();
        var url = link.GetProperty("url").GetString()!;
        var pdf = await _factory.ClientFor(w.Host).GetByteArrayAsync(url);
        Assert.Equal("%PDF"u8.ToArray(), pdf[..4]);

        var other = await TenantSeeder.CreateAsync(_factory.Services, "Outra");
        Assert.Equal(HttpStatusCode.NotFound, (await _factory.ClientFor(other.Hosts[0].Value).GetAsync(url)).StatusCode);

        var report = await teacher.GetAsync("/api/reports/attendance.pdf?from=2026-01-01&to=2026-12-31");
        Assert.Equal("%PDF"u8.ToArray(), (await report.Content.ReadAsByteArrayAsync())[..4]);
    }

    [Fact]
    public async Task Student_history_groups_attendance_by_period_and_notes_follow_the_author_rule()
    {
        var w = await WorldAsync();
        await RecordLessonsAsync(w);
        var teacher = w.Client(w.Teacher);

        var history = await teacher.GetFromJsonAsync<JsonElement>($"/api/students/{w.Student}/history");
        var period = history.GetProperty("attendance")[0];
        Assert.Equal("2º semestre", period.GetProperty("periodName").GetString());
        Assert.Equal(2, period.GetProperty("present").GetInt32() + period.GetProperty("absent").GetInt32());

        var note = await IdAsync(await teacher.PostAsJsonAsync($"/api/students/{w.Student}/notes", new { body = "Medo de água funda." }));
        Assert.Single((await w.Client(w.Manager).GetFromJsonAsync<List<JsonElement>>($"/api/students/{w.Student}/notes"))!);

        // A teacher outside the class does not see the student; the manager removes any note.
        var stranger = Guid.NewGuid();
        await AccessSeeder.AddToSchoolAsync(_factory.Services, w.TenantId, stranger, w.School, SchoolRole.Teacher);
        Assert.Equal(HttpStatusCode.NotFound, (await w.Client(stranger).GetAsync($"/api/students/{w.Student}/notes")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await w.Client(w.Manager).DeleteAsync($"/api/students/{w.Student}/notes/{note}")).StatusCode);
    }

    [Fact]
    public async Task Renewal_inside_the_warning_window_shows_the_badge_in_the_list()
    {
        var w = await WorldAsync();
        var manager = w.Client(w.Manager);
        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(-3));
        var enrollment = (await manager.GetFromJsonAsync<StudentProfileDto>($"/api/students/{w.Student}"))!.Enrollments[0].Id;

        await manager.PutAsJsonAsync($"/api/students/{w.Student}/enrollments/{enrollment}/renewal", new { date = today.AddDays(30) });
        var far = await manager.GetFromJsonAsync<JsonElement>("/api/students");
        Assert.Equal(JsonValueKind.Null, far.GetProperty("items")[0].GetProperty("classes")[0].GetProperty("renewalInDays").ValueKind);

        await manager.PutAsJsonAsync($"/api/students/{w.Student}/enrollments/{enrollment}/renewal", new { date = today.AddDays(5) });
        var near = await manager.GetFromJsonAsync<JsonElement>("/api/students");
        Assert.Equal(5, near.GetProperty("items")[0].GetProperty("classes")[0].GetProperty("renewalInDays").GetInt32());
        Assert.Equal(HttpStatusCode.Forbidden, (await w.Client(w.Teacher).PutAsJsonAsync(
            $"/api/students/{w.Student}/enrollments/{enrollment}/renewal", new { date = today })).StatusCode);
    }

    [Fact]
    public async Task Retention_deletes_inactive_students_with_their_history_only_when_turned_on()
    {
        var w = await WorldAsync();
        await RecordLessonsAsync(w);
        await IdAsync(await w.Client(w.Teacher).PostAsJsonAsync("/api/evaluations", new { studentId = w.Student }));
        await w.Client(w.Manager).PostAsync($"/api/students/{w.Student}/deactivate", null);
        await using var db = new Npgsql.NpgsqlConnection(postgres.ConnectionString);
        await Dapper.SqlMapper.ExecuteAsync(db, "update students set inactive_since = now() - interval '100 days' where id = @Id", new { Id = w.Student });

        async Task<int> PurgeAsync()
        {
            await using var scope = Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.CreateAsyncScope(_factory.Services);
            return await Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions
                .GetRequiredService<IStudentRetentionStore>(scope.ServiceProvider).PurgeAsync(DateTimeOffset.UtcNow, default);
        }

        // Retention off: nothing is deleted.
        await PurgeAsync();
        Assert.Equal(HttpStatusCode.OK, (await w.Client(w.Manager).GetAsync($"/api/students/{w.Student}")).StatusCode);

        Assert.Equal(HttpStatusCode.Forbidden, (await w.Client(w.Manager).PutAsJsonAsync("/api/student-retention", new { days = 30 })).StatusCode);
        await Dapper.SqlMapper.ExecuteAsync(db, "insert into tenant_settings (tenant_id, inactive_student_retention_days, updated_at) values (@T, 365, now())",
            new { T = w.TenantId });
        var profile = await w.Client(w.Manager).GetFromJsonAsync<JsonElement>($"/api/students/{w.Student}");
        Assert.Equal(JsonValueKind.String, profile.GetProperty("deletesAt").ValueKind);
        await PurgeAsync();
        Assert.Equal(HttpStatusCode.OK, (await w.Client(w.Manager).GetAsync($"/api/students/{w.Student}")).StatusCode);

        await Dapper.SqlMapper.ExecuteAsync(db, "update tenant_settings set inactive_student_retention_days = 30 where tenant_id = @T", new { T = w.TenantId });
        Assert.Equal(1, await PurgeAsync());
        foreach (var table in new[] { "students", "enrollments", "attendances", "evaluations" })
            Assert.Equal(0, await Dapper.SqlMapper.ExecuteScalarAsync<int>(db,
                $"select count(*) from {table} where {(table == "students" ? "id" : "student_id")} = @Id", new { Id = w.Student }));
        Assert.Equal(1, await Dapper.SqlMapper.ExecuteScalarAsync<int>(db, "select count(*) from student_deletions where student_id = @Id", new { Id = w.Student }));
    }

    [Fact]
    public async Task Exportable_reports_respect_the_class_scope_of_the_teacher()
    {
        var w = await WorldAsync();
        var manager = w.Client(w.Manager);
        var otherClass = await IdAsync(await manager.PostAsJsonAsync("/api/classes", new
        {
            name = "Tarde", teacherId = w.Manager, capacity = 10, levelId = w.FirstLevel,
            schedules = new[] { new { weekday = 2, start = "15:00:00", end = "16:00:00" } }
        }));
        var stranger = await IdAsync(await manager.PostAsJsonAsync("/api/students",
            new { student = new { fullName = "Bia", guardianName = "R", specialAttention = false }, classGroupId = otherClass }));
        await manager.PostAsync($"/api/students/{w.Student}/deactivate", null);
        await manager.PostAsync($"/api/students/{stranger}/deactivate", null);

        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(-3));
        string[] Names(byte[] xlsx)
        {
            using var book = new ClosedXML.Excel.XLWorkbook(new MemoryStream(xlsx));
            return book.Worksheets.First().RowsUsed().Skip(1).Select(r => r.Cell(1).GetString()).OrderBy(n => n).ToArray();
        }
        var url = $"/api/reports/inactive-students.xlsx?from={today.AddDays(-1):yyyy-MM-dd}&to={today.AddDays(1):yyyy-MM-dd}";
        Assert.Equal(["Ana", "Bia"], Names(await manager.GetByteArrayAsync(url)));
        Assert.Equal(["Ana"], Names(await w.Client(w.Teacher).GetByteArrayAsync(url)));

        foreach (var pdf in new[] { "/api/reports/active-students.pdf", $"/api/reports/level-progressions.pdf?from=2026-01-01&to=2026-12-31" })
            Assert.Equal("%PDF"u8.ToArray(), (await w.Client(w.Teacher).GetByteArrayAsync(pdf))[..4]);
    }

    private async Task RecordLessonsAsync(World w)
    {
        foreach (var monday in new[] { new DateOnly(2026, 11, 30), new DateOnly(2026, 11, 23) })
            await w.Client(w.Teacher).PutAsJsonAsync($"/api/classes/{w.ClassId}/attendance", new { date = monday, start = "09:00:00" });
    }

    private sealed record World(ApiFactory Factory, Guid TenantId, string Host, Guid School, Guid Manager, Guid Teacher,
        Guid ClassId, Guid Student, Guid FirstLevel, Guid SecondLevel)
    {
        public HttpClient Client(Guid user)
        {
            var client = Factory.ClientFor(Host, user);
            client.DefaultRequestHeaders.Add(AccessPolicyExtensions.SchoolHeader, School.ToString());
            return client;
        }
    }

    private async Task<World> WorldAsync()
    {
        var tenant = await TenantSeeder.CreateAsync(_factory.Services, "Rede Azul");
        var school = await AccessSeeder.CreateSchoolAsync(_factory.Services, tenant.Id);
        var (admin, manager, teacher) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        await AccessSeeder.MakeTenantAdminAsync(_factory.Services, tenant.Id, admin);
        await AccessSeeder.AddToSchoolAsync(_factory.Services, tenant.Id, manager, school.Id, SchoolRole.Manager);
        await AccessSeeder.AddToSchoolAsync(_factory.Services, tenant.Id, teacher, school.Id, SchoolRole.Teacher);
        var w = new World(_factory, tenant.Id, tenant.Hosts[0].Value, school.Id, manager, teacher, Guid.Empty, Guid.Empty,
            Guid.Empty, Guid.Empty);

        var first = await IdAsync(await w.Client(admin).PostAsJsonAsync("/api/levels", new
        {
            name = "Básico", isActive = true, competencies = new[] { new { name = "Respiração" }, new { name = "Flutuação" } }
        }));
        var second = await IdAsync(await w.Client(admin).PostAsJsonAsync("/api/levels",
            new { name = "Intermediário", isActive = true, competencies = Array.Empty<object>() }));
        var classId = await IdAsync(await w.Client(manager).PostAsJsonAsync("/api/classes", new
        {
            name = "Manhã", teacherId = teacher, capacity = 10, levelId = first,
            schedules = new[] { new { weekday = 1, start = "09:00:00", end = "10:00:00" } }
        }));
        var student = await IdAsync(await w.Client(manager).PostAsJsonAsync("/api/students",
            new { student = new { fullName = "Ana", guardianName = "Resp", specialAttention = false }, classGroupId = classId }));
        await w.Client(manager).PostAsJsonAsync("/api/school/evaluation-periods",
            new { name = "2º semestre", startDate = "2026-07-01", endDate = "2026-12-31" });

        return w with { ClassId = classId, Student = student, FirstLevel = first, SecondLevel = second };
    }

    private static async Task<Guid> IdAsync(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    private static async Task AssertCodeAsync(HttpResponseMessage response, string code)
    {
        var body = await response.Content.ReadAsStringAsync();
        using var problem = JsonDocument.Parse(body);
        Assert.True(problem.RootElement.TryGetProperty("code", out var actual), body);
        Assert.Equal(code, actual.GetString());
    }

    public async Task DisposeAsync() => await _factory.DisposeAsync();
}
