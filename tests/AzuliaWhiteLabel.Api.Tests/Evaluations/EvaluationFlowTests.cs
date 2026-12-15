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
