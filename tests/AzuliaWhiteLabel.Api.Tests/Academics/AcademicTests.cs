using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AzuliaWhiteLabel.Api.Access;
using AzuliaWhiteLabel.Api.Tests.Infrastructure;
using AzuliaWhiteLabel.Application.Academics;
using AzuliaWhiteLabel.Application.Classes;
using AzuliaWhiteLabel.Application.Students;
using AzuliaWhiteLabel.Domain.Access;
using AzuliaWhiteLabel.Domain.Evaluations;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace AzuliaWhiteLabel.Api.Tests.Academics;

/// <summary>Levels (040), periods (031), classes (041/042), students and enrollments (043/044).</summary>
[Collection(PostgresCollection.Name)]
public sealed class AcademicTests(PostgresFixture postgres) : IAsyncLifetime
{
    private ApiFactory _factory = null!;
    private Guid _level;

    public Task InitializeAsync()
    {
        _factory = new ApiFactory(postgres);
        return Task.CompletedTask;
    }

    [Fact]
    public async Task Level_competencies_keep_their_ids_and_levels_reorder()
    {
        var world = await WorldAsync();
        var admin = world.Client(world.Admin);

        var first = await CreateLevelAsync(admin, "Iniciante", "Respiração", "Flutuação");
        var second = await CreateLevelAsync(admin, "Avançado");
        var levels = (await admin.GetFromJsonAsync<List<LevelDto>>("/api/levels"))!;
        var kept = levels.Single(l => l.Id == first).Competencies[0];

        await admin.PutAsJsonAsync($"/api/levels/{first}", new
        {
            name = "Iniciante", isActive = true,
            competencies = new object[] { new { id = kept.Id, name = "Respiração controlada" }, new { name = "Apneia" } }
        });
        Assert.Equal(HttpStatusCode.NoContent,
            (await admin.PutAsJsonAsync("/api/levels/order", new { levelIds = new[] { second, first, _level } })).StatusCode);

        levels = (await admin.GetFromJsonAsync<List<LevelDto>>("/api/levels"))!;
        Assert.Equal([second, first, _level], levels.Select(l => l.Id));
        var updated = levels.Single(l => l.Id == first).Competencies;
        Assert.Equal((kept.Id, "Respiração controlada"), (updated[0].Id, updated[0].Name));
        Assert.Equal(["Respiração controlada", "Apneia"], updated.Select(c => c.Name));
    }

    [Fact]
    public async Task Concurrent_period_openings_leave_one_active_and_the_job_closes_expired_ones()
    {
        var world = await WorldAsync();
        var manager = world.Client(world.Manager);

        var attempts = await Task.WhenAll(Enumerable.Range(0, 6).Select(i => manager.PostAsJsonAsync(
            "/api/school/evaluation-periods", new { name = $"Período {i}", startDate = "2026-01-01", endDate = "2026-06-30" })));
        Assert.Contains(attempts, r => r.StatusCode == HttpStatusCode.Created);
        var periods = (await manager.GetFromJsonAsync<List<EvaluationPeriodDto>>("/api/school/evaluation-periods"))!;
        Assert.Single(periods, p => p.IsActive);

        // The job closes every period whose last day has passed (the ones above ended on 2026-06-30) and logs the run.
        var summary = await _factory.Services.GetRequiredService<AzuliaWhiteLabel.Infrastructure.Jobs.IJobTrigger>()
            .RunNowAsync("close-expired-evaluation-periods", default);
        Assert.EndsWith("closed", summary);
        await using var connection = new NpgsqlConnection(postgres.ConnectionString);
        await connection.OpenAsync();
        await using var count = new NpgsqlCommand(
            "select count(*) from job_runs where job = 'close-expired-evaluation-periods' and status = 'succeeded'", connection);
        Assert.True((long)(await count.ExecuteScalarAsync())! >= 1);

        periods = (await manager.GetFromJsonAsync<List<EvaluationPeriodDto>>("/api/school/evaluation-periods"))!;
        Assert.DoesNotContain(periods, p => p.IsActive);
    }

    [Fact]
    public async Task Coordinator_saves_a_class_keeping_coordinators_and_wall_clock_times()
    {
        var world = await WorldAsync();
        var classId = await CreateClassAsync(world.Client(world.Manager), "Turma A", world.Teacher, coordinators: [world.Coordinator]);

        var coordinator = world.Client(world.Coordinator);
        var current = (await coordinator.GetFromJsonAsync<ClassGroupDto>($"/api/classes/{classId}"))!;
        var saved = await coordinator.PutAsJsonAsync($"/api/classes/{classId}", new
        {
            name = "Turma A (manhã)", teacherId = world.Teacher, capacity = 10, schedules = current.Schedules,
            coordinatorIds = current.CoordinatorIds
        });
        Assert.Equal(HttpStatusCode.NoContent, saved.StatusCode);

        var after = (await coordinator.GetFromJsonAsync<ClassGroupDto>($"/api/classes/{classId}"))!;
        Assert.Equal([world.Coordinator], after.CoordinatorIds);
        Assert.Equal(new ScheduleDto(1, new TimeOnly(8, 0), new TimeOnly(9, 0)), after.Schedules.Single());
    }

    [Fact]
    public async Task Teachers_and_limited_coordinators_see_only_their_classes_and_students()
    {
        var world = await WorldAsync();
        var manager = world.Client(world.Manager);
        var mine = await CreateClassAsync(manager, "Do professor", world.Teacher);
        var other = await CreateClassAsync(manager, "De outro", teacher: null);
        await CreateStudentAsync(manager, "Ana Visível", mine);
        await CreateStudentAsync(manager, "Bruno Oculto", other);

        var teacherClasses = (await world.Client(world.Teacher).GetFromJsonAsync<List<ClassGroupListItemDto>>("/api/classes"))!;
        Assert.Equal([mine], teacherClasses.Select(c => c.Id));

        var page = (await world.Client(world.Teacher).GetFromJsonAsync<StudentPageDto>("/api/students"))!;
        Assert.Equal(["Ana Visível"], page.Items.Select(s => s.FullName));

        var hidden = page.Items.Single();
        var profile = (await world.Client(world.Teacher).GetFromJsonAsync<StudentProfileDto>($"/api/students/{hidden.Id}"))!;
        Assert.Null(profile.Guardian);

        var coordinatorSees = (await world.Client(world.Coordinator).GetFromJsonAsync<List<ClassGroupListItemDto>>("/api/classes"))!;
        Assert.Empty(coordinatorSees);
        await manager.PutAsJsonAsync($"/api/team/members/{world.Coordinator}/role", new { role = "coordinator", seesAllClasses = true });
        coordinatorSees = (await world.Client(world.Coordinator).GetFromJsonAsync<List<ClassGroupListItemDto>>("/api/classes"))!;
        Assert.Contains(coordinatorSees, c => c.Id == other);
    }

    [Fact]
    public async Task Failed_enrollment_leaves_no_orphan_student()
    {
        var world = await WorldAsync();
        var manager = world.Client(world.Manager);
        var full = await CreateClassAsync(manager, "Lotada", world.Teacher, capacity: 1);
        await CreateStudentAsync(manager, "Primeira", full);

        var refused = await manager.PostAsJsonAsync("/api/students", StudentBody("Segunda", full, _level));
        await AssertCodeAsync(refused, "Student.ClassFull");

        var page = (await manager.GetFromJsonAsync<StudentPageDto>("/api/students?search=Segunda"))!;
        Assert.Empty(page.Items);
    }

    [Fact]
    public async Task Moving_is_atomic_duplicates_are_refused_and_students_are_never_left_without_a_class()
    {
        var world = await WorldAsync();
        var manager = world.Client(world.Manager);
        var from = await CreateClassAsync(manager, "Origem", world.Teacher);
        var to = await CreateClassAsync(manager, "Destino", world.Teacher, capacity: 1);
        var occupied = await CreateStudentAsync(manager, "Ocupante", to);
        var student = await CreateStudentAsync(manager, "Mover", from);

        // Destination full: the move fails and the student keeps the origin.
        await AssertCodeAsync(await manager.PostAsJsonAsync($"/api/students/{student}/move",
            new { fromClassGroupId = from, toClassGroupId = to }), "Student.ClassFull");
        Assert.Equal(["Origem"], await ActiveClassesAsync(manager, student));

        await AssertCodeAsync(await manager.PostAsJsonAsync($"/api/students/{student}/enroll", new { classGroupId = from }),
            "Student.AlreadyEnrolled");

        await manager.PostAsJsonAsync($"/api/students/{occupied}/unenroll", new { classGroupId = to });
        Assert.Equal(["Aguardando distribuição"], await ActiveClassesAsync(manager, occupied));

        Assert.Equal(HttpStatusCode.NoContent, (await manager.PostAsJsonAsync($"/api/students/{student}/move",
            new { fromClassGroupId = from, toClassGroupId = to })).StatusCode);
        Assert.Equal(["Destino"], await ActiveClassesAsync(manager, student));

        Assert.Equal(HttpStatusCode.NoContent, (await manager.PostAsync($"/api/students/{student}/deactivate", null)).StatusCode);
        Assert.Equal(["Inativos"], await ActiveClassesAsync(manager, student));
    }

    [Fact]
    public async Task Student_without_level_must_get_one_to_enter_a_regular_class()
    {
        var world = await WorldAsync();
        var manager = world.Client(world.Manager);
        var level = await CreateLevelAsync(world.Client(world.Admin), "Básico");
        var noLevelClass = await CreateClassAsync(manager, "Sem nível", world.Teacher);
        var waiting = (await manager.GetFromJsonAsync<List<ClassGroupListItemDto>>("/api/classes"))!
            .Single(c => c.Holding == "pendingDistribution").Id;
        var student = await CreateStudentAsync(manager, "Novo", waiting, withLevel: false);

        await AssertCodeAsync(await manager.PostAsJsonAsync($"/api/students/{student}/move",
            new { fromClassGroupId = waiting, toClassGroupId = noLevelClass }), "Student.LevelRequired");
        Assert.Equal(HttpStatusCode.NoContent, (await manager.PostAsJsonAsync($"/api/students/{student}/move",
            new { fromClassGroupId = waiting, toClassGroupId = noLevelClass, levelId = level })).StatusCode);

        var profile = (await manager.GetFromJsonAsync<StudentProfileDto>($"/api/students/{student}"))!;
        Assert.Equal(level, profile.LevelId);
        Assert.NotNull(profile.Guardian);
    }

    [Fact]
    public async Task New_school_is_born_with_its_holding_classes()
    {
        var world = await WorldAsync();
        var created = await world.Client(world.Admin).PostAsJsonAsync("/api/schools", new { name = "Nova Unidade" });
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        var classes = (await world.Client(world.Admin, id).GetFromJsonAsync<List<ClassGroupListItemDto>>("/api/classes"))!;

        Assert.Equal(["pendingDistribution", "excluded", "inactive"], classes.Select(c => c.Holding!).OrderBy(h => h == "inactive").ThenBy(h => h == "excluded"));
    }

    [Fact]
    public async Task Admin_customizes_the_evaluation_scale_and_teachers_cannot()
    {
        var world = await WorldAsync();
        var admin = world.Client(world.Admin);
        var model = (await admin.GetFromJsonAsync<EvaluationModel>("/api/evaluation-model"))!;
        var scale = model with
        {
            CompetencyGrades =
            [
                new("NY", "Ainda não", 0, "Não realiza a habilidade."), new("D", "Em desenvolvimento", 1),
                new("P", "Proficiente", 2), new("A", "Avançado", 3, "Realiza com controle e ensina o colega.")
            ]
        };

        Assert.Equal(HttpStatusCode.Forbidden,
            (await world.Client(world.Teacher).PutAsJsonAsync("/api/evaluation-model", scale)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PutAsJsonAsync("/api/evaluation-model", scale)).StatusCode);
        await AssertCodeAsync(await admin.PutAsJsonAsync("/api/evaluation-model",
            model with { CompetencyGrades = [new("A", "Domina", 1)] }), "Evaluation.ModelInvalid");

        var saved = (await world.Client(world.Teacher).GetFromJsonAsync<EvaluationModel>("/api/evaluation-model"))!;
        Assert.Equal(scale.CompetencyGrades, saved.CompetencyGrades);
    }

    private sealed record World(ApiFactory Factory, string Host, Guid School, Guid Admin, Guid Manager, Guid Coordinator, Guid Teacher)
    {
        public HttpClient Client(Guid userId, Guid? school = null)
        {
            var client = Factory.ClientFor(Host, userId);
            client.DefaultRequestHeaders.Add(AccessPolicyExtensions.SchoolHeader, (school ?? School).ToString());
            return client;
        }
    }

    private async Task<World> WorldAsync()
    {
        var tenant = await TenantSeeder.CreateAsync(_factory.Services, "Rede Azul");
        var school = await AccessSeeder.CreateSchoolAsync(_factory.Services, tenant.Id);
        var (admin, manager, coordinator, teacher) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        await AccessSeeder.MakeTenantAdminAsync(_factory.Services, tenant.Id, admin);
        await AccessSeeder.AddToSchoolAsync(_factory.Services, tenant.Id, manager, school.Id, SchoolRole.Manager);
        await AccessSeeder.AddToSchoolAsync(_factory.Services, tenant.Id, coordinator, school.Id, SchoolRole.Coordinator);
        await AccessSeeder.AddToSchoolAsync(_factory.Services, tenant.Id, teacher, school.Id, SchoolRole.Teacher);
        var world = new World(_factory, tenant.Hosts[0].Value, school.Id, admin, manager, coordinator, teacher);
        _level = await CreateLevelAsync(world.Client(admin), $"Nível {Guid.NewGuid():N}");
        return world;
    }

    private static async Task<Guid> CreateLevelAsync(HttpClient admin, string name, params string[] competencies)
    {
        var response = await admin.PostAsJsonAsync("/api/levels", new
        {
            name, isActive = true, competencies = competencies.Select(c => new { name = c }).ToArray()
        });
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    private static async Task<Guid> CreateClassAsync(HttpClient client, string name, Guid? teacher, int capacity = 20,
        Guid[]? coordinators = null)
    {
        var response = await client.PostAsJsonAsync("/api/classes", new
        {
            name, teacherId = teacher, capacity,
            schedules = new[] { new { weekday = 1, start = "08:00:00", end = "09:00:00" } },
            coordinatorIds = coordinators ?? []
        });
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    private static object StudentBody(string name, Guid classId, Guid? level = null) => new
    {
        student = new { fullName = name, guardianName = "Responsável", birthDate = "2015-04-02", levelId = level, specialAttention = false },
        classGroupId = classId
    };

    private async Task<Guid> CreateStudentAsync(HttpClient client, string name, Guid classId, bool withLevel = true)
    {
        var response = await client.PostAsJsonAsync("/api/students", StudentBody(name, classId, withLevel ? _level : null));
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    private static async Task<List<string>> ActiveClassesAsync(HttpClient client, Guid student)
        => (await client.GetFromJsonAsync<StudentProfileDto>($"/api/students/{student}"))!
            .Enrollments.Where(e => e.IsActive).Select(e => e.ClassName).ToList();

    private static async Task AssertCodeAsync(HttpResponseMessage response, string code)
    {
        var body = await response.Content.ReadAsStringAsync();
        using var problem = JsonDocument.Parse(body);
        Assert.True(problem.RootElement.TryGetProperty("code", out var actual), body);
        Assert.Equal(code, actual.GetString());
    }

    public async Task DisposeAsync() => await _factory.DisposeAsync();
}
