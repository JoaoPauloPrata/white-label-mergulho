using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using AzuliaWhiteLabel.Api.Access;
using AzuliaWhiteLabel.Api.Tests.Infrastructure;
using AzuliaWhiteLabel.Domain.Access;
using static AzuliaWhiteLabel.Api.Tests.Mcp.McpTestClient;

namespace AzuliaWhiteLabel.Api.Tests.Mcp;

/// <summary>Typed read tools of the MCP (task 152): same data and same scope as the interface.</summary>
[Collection(PostgresCollection.Name)]
public sealed class McpReadToolsTests(PostgresFixture postgres) : IAsyncLifetime
{
    private static readonly DateOnly Monday = new(2026, 11, 30);

    private ApiFactory _factory = null!;

    public Task InitializeAsync()
    {
        _factory = new ApiFactory(postgres);
        return Task.CompletedTask;
    }

    [Fact]
    public async Task Read_tools_are_listed_as_read_only()
    {
        var w = await WorldAsync();
        var (_, token) = await CreateTokenAsync(_factory.ClientFor(w.Host, w.Manager));

        var tools = (await RpcAsync(_factory, w.Host, token, "tools/list", null))["tools"]!.AsArray();

        string[] read =
        [
            "get_school_dashboard", "get_network_dashboard", "list_schools", "list_students", "get_student",
            "list_classes", "get_class", "list_levels", "get_week_schedule", "get_attendance_report",
            "get_attendance_sheet", "list_evaluation_periods", "list_evaluations", "get_evaluation", "list_team",
            "list_wall_posts", "list_library", "list_notifications"
        ];
        foreach (var name in read)
        {
            var tool = tools.SingleOrDefault(t => t!["name"]!.GetValue<string>() == name);
            Assert.True(tool is not null, $"{name} is missing");
            Assert.True(tool!["annotations"]?["readOnlyHint"]?.GetValue<bool>(), $"{name} is not read-only");
        }
    }

    [Fact]
    public async Task Manager_reads_students_classes_attendance_and_dashboard_of_the_only_school()
    {
        var w = await WorldAsync();
        var (_, token) = await CreateTokenAsync(_factory.ClientFor(w.Host, w.Manager));
        Task<JsonNode> Call(string tool, JsonObject args) => CallToolAsync(_factory, w.Host, token, tool, args);

        // No schoolId: the manager has a single school.
        var students = Json(await Call("list_students", new JsonObject()));
        Assert.Equal(3, students["total"]!.GetValue<int>());

        var found = Json(await Call("list_students", new JsonObject { ["search"] = "Bia" }));
        Assert.Equal("Bia Souza", found["items"]![0]!["fullName"]!.GetValue<string>());

        // Besides the holding classes every school has.
        var classes = Json(await Call("list_classes", new JsonObject())).AsArray();
        Assert.Equal(2, classes.Count(c => c!["holding"] is null));

        var morning = Json(await Call("get_class", new JsonObject { ["classGroupId"] = w.MorningClass.ToString() }));
        Assert.Equal(2, morning["students"]!["total"]!.GetValue<int>());
        Assert.Equal(2, morning["class"]!["activeEnrollments"]!.GetValue<int>());

        var student = Json(await Call("get_student", new JsonObject { ["studentId"] = w.Students[0].ToString() }));
        Assert.Equal("Ana Lima", student["profile"]!["fullName"]!.GetValue<string>());
        Assert.NotNull(student["history"]);

        var report = Json(await Call("get_attendance_report", new JsonObject
        {
            ["from"] = Monday.AddDays(-7).ToString("yyyy-MM-dd"), ["to"] = Monday.ToString("yyyy-MM-dd"),
            ["classGroupId"] = w.MorningClass.ToString()
        }));
        var absent = report["students"]!.AsArray().Single(s => s!["studentId"]!.GetValue<Guid>() == w.Students[0]);
        Assert.Equal((1, 0, 1), (absent!["lessons"]!.GetValue<int>(), absent["present"]!.GetValue<int>(), absent["absent"]!.GetValue<int>()));

        var sheet = Json(await Call("get_attendance_sheet", new JsonObject
        {
            ["classGroupId"] = w.MorningClass.ToString(), ["date"] = Monday.ToString("yyyy-MM-dd"), ["start"] = "09:00"
        }));
        Assert.True(sheet["taken"]!.GetValue<bool>());

        var schedule = Json(await Call("get_week_schedule", new JsonObject { ["week"] = Monday.ToString("yyyy-MM-dd") }));
        Assert.Contains(schedule.AsArray(), c => c!["id"]!.GetValue<Guid>() == w.MorningClass);
        Assert.Contains(schedule.AsArray(), c => c!["id"]!.GetValue<Guid>() == w.EveningClass);

        var dashboard = Json(await Call("get_school_dashboard", new JsonObject
        {
            ["from"] = "2026-01-01", ["to"] = "2026-12-31"
        }));
        Assert.Equal(3, dashboard["activeStudents"]!.GetValue<int>());

        var levels = Json(await Call("list_levels", new JsonObject())).AsArray();
        Assert.Single(levels);
        Assert.Contains("Básico", levels.ToJsonString(new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
    }

    [Fact]
    public async Task Teacher_reads_only_own_classes_and_cannot_read_the_network()
    {
        var w = await WorldAsync();
        var (_, token) = await CreateTokenAsync(_factory.ClientFor(w.Host, w.Teacher));
        Task<JsonNode> Call(string tool, JsonObject args) => CallToolAsync(_factory, w.Host, token, tool, args);

        var classes = Json(await Call("list_classes", new JsonObject())).AsArray();
        Assert.Equal(w.MorningClass, Assert.Single(classes, c => c!["holding"] is null)!["id"]!.GetValue<Guid>());
        Assert.DoesNotContain(classes, c => c!["id"]!.GetValue<Guid>() == w.EveningClass);

        var notMine = await Call("get_class", new JsonObject { ["classGroupId"] = w.EveningClass.ToString() });
        Assert.True(notMine["isError"]!.GetValue<bool>());

        var network = await Call("get_network_dashboard", new JsonObject());
        Assert.True(network["isError"]!.GetValue<bool>());
        Assert.Contains("Access.TenantAdminRequired", Text(network));
    }

    [Fact]
    public async Task Admin_with_several_schools_must_choose_one()
    {
        var w = await WorldAsync();
        await AccessSeeder.CreateSchoolAsync(_factory.Services, w.TenantId);
        var (_, token) = await CreateTokenAsync(_factory.ClientFor(w.Host, w.Admin));
        Task<JsonNode> Call(string tool, JsonObject args) => CallToolAsync(_factory, w.Host, token, tool, args);

        var withoutSchool = await Call("list_students", new JsonObject());
        Assert.True(withoutSchool["isError"]!.GetValue<bool>());
        Assert.Contains("schoolId", Text(withoutSchool));
        Assert.Contains(w.SchoolId.ToString(), Text(withoutSchool));

        var students = Json(await Call("list_students", new JsonObject { ["schoolId"] = w.SchoolId.ToString() }));
        Assert.Equal(3, students["total"]!.GetValue<int>());

        var network = Json(await Call("get_network_dashboard", new JsonObject { ["from"] = "2026-01-01", ["to"] = "2026-12-31" }));
        Assert.Equal(3, network["totals"]!["activeStudents"]!.GetValue<int>());
        Assert.Equal(2, Json(await Call("list_schools", new JsonObject())).AsArray().Count);
    }

    /// <summary>
    /// One school with a manager and a teacher; a morning class of the teacher (Ana, Bia) and an evening class (Caio);
    /// attendance of the morning lesson on <see cref="Monday"/> with Ana absent.
    /// </summary>
    private async Task<World> WorldAsync()
    {
        var tenant = await TenantSeeder.CreateAsync(_factory.Services, "Rede Azul");
        var school = await AccessSeeder.CreateSchoolAsync(_factory.Services, tenant.Id);
        var (admin, manager, teacher) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        await AccessSeeder.MakeTenantAdminAsync(_factory.Services, tenant.Id, admin);
        await AccessSeeder.AddToSchoolAsync(_factory.Services, tenant.Id, manager, school.Id, SchoolRole.Manager);
        await AccessSeeder.AddToSchoolAsync(_factory.Services, tenant.Id, teacher, school.Id, SchoolRole.Teacher);
        var host = tenant.Hosts[0].Value;
        HttpClient As(Guid user)
        {
            var client = _factory.ClientFor(host, user);
            client.DefaultRequestHeaders.Add(AccessPolicyExtensions.SchoolHeader, school.Id.ToString());
            return client;
        }

        var level = await IdAsync(await As(admin).PostAsJsonAsync("/api/levels",
            new { name = "Básico", isActive = true, competencies = Array.Empty<object>() }));
        async Task<Guid> Class(string name, Guid? teacherId, string start, string end) => await IdAsync(await As(admin).PostAsJsonAsync("/api/classes", new
        {
            name, teacherId, capacity = 10, levelId = level,
            schedules = new[] { new { weekday = 1, start, end } }
        }));
        async Task<Guid> Student(string name, Guid classId) => await IdAsync(await As(admin).PostAsJsonAsync("/api/students",
            new { student = new { fullName = name, guardianName = "Responsável", specialAttention = false }, classGroupId = classId }));

        var morning = await Class("Manhã", teacher, "09:00:00", "10:00:00");
        var evening = await Class("Noite", null, "19:00:00", "20:00:00");
        Guid[] students = [await Student("Ana Lima", morning), await Student("Bia Souza", morning), await Student("Caio Reis", evening)];

        var taken = await As(teacher).PutAsJsonAsync($"/api/classes/{morning}/attendance",
            new { date = Monday, start = "09:00:00", absentStudentIds = new[] { students[0] } });
        Assert.True(taken.IsSuccessStatusCode, await taken.Content.ReadAsStringAsync());

        return new World(tenant.Id, host, school.Id, admin, manager, teacher, morning, evening, students);
    }

    private static async Task<Guid> IdAsync(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    private sealed record World(
        Guid TenantId, string Host, Guid SchoolId, Guid Admin, Guid Manager, Guid Teacher, Guid MorningClass,
        Guid EveningClass, Guid[] Students);

    public async Task DisposeAsync() => await _factory.DisposeAsync();
}
