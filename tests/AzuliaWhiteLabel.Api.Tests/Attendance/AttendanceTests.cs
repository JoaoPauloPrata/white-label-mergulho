using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AzuliaWhiteLabel.Api.Access;
using AzuliaWhiteLabel.Api.Tests.Infrastructure;
using AzuliaWhiteLabel.Application.Attendance;
using AzuliaWhiteLabel.Domain.Access;
using Npgsql;

namespace AzuliaWhiteLabel.Api.Tests.Attendance;

/// <summary>Schedule (060), attendance (061) and attendance report (062).</summary>
[Collection(PostgresCollection.Name)]
public sealed class AttendanceTests(PostgresFixture postgres) : IAsyncLifetime
{
    // A Monday in the past: lessons below happen on Mondays (weekday 1).
    private static readonly DateOnly Monday = new(2026, 11, 30);

    private ApiFactory _factory = null!;

    public Task InitializeAsync()
    {
        _factory = new ApiFactory(postgres);
        return Task.CompletedTask;
    }

    [Fact]
    public async Task Schedule_shows_wall_clock_times_and_no_holding_classes()
    {
        var w = await WorldAsync();

        var week = (await w.Client(w.Teacher).GetFromJsonAsync<List<ScheduleClassDto>>($"/api/schedule?week={Monday.AddDays(2):yyyy-MM-dd}"))!;

        var lesson = Assert.Single(week);
        Assert.Equal(w.ClassId, lesson.Id);
        Assert.Equal((1, new TimeOnly(19, 0)), (lesson.Schedules[0].Weekday, lesson.Schedules[0].Start));
        Assert.Equal(2, lesson.ActiveEnrollments);
    }

    [Fact]
    public async Task Redoing_the_attendance_overwrites_and_concurrent_saves_make_one_session()
    {
        var w = await WorldAsync();
        var teacher = w.Client(w.Teacher);
        var url = $"/api/classes/{w.ClassId}/attendance";

        var saves = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => teacher.PutAsJsonAsync(url,
            new { date = Monday, start = "19:00:00", absentStudentIds = new[] { w.Students[0] } })));
        Assert.All(saves, r => Assert.Equal(HttpStatusCode.NoContent, r.StatusCode));

        var sheet = (await teacher.GetFromJsonAsync<AttendanceSheetDto>($"{url}?date={Monday:yyyy-MM-dd}&start=19:00"))!;
        Assert.True(sheet.Taken);
        Assert.Equal(["absent", "present"], sheet.Students.OrderBy(s => s.StudentId == w.Students[0] ? 0 : 1).Select(s => s.Status));
        Assert.All(sheet.Students, s => Assert.Equal("manual", s.Source));

        await teacher.PutAsJsonAsync(url, new { date = Monday, start = "19:00:00", absentStudentIds = Array.Empty<Guid>() });
        sheet = (await teacher.GetFromJsonAsync<AttendanceSheetDto>($"{url}?date={Monday:yyyy-MM-dd}&start=19:00"))!;
        Assert.All(sheet.Students, s => Assert.Equal("present", s.Status));

        await using var connection = new NpgsqlConnection(postgres.ConnectionString);
        await connection.OpenAsync();
        await using var count = new NpgsqlCommand("select count(*) from class_sessions where class_group_id = @id", connection);
        count.Parameters.AddWithValue("id", w.ClassId);
        Assert.Equal(1L, await count.ExecuteScalarAsync());
    }

    [Fact]
    public async Task Teacher_takes_attendance_only_of_own_classes_and_only_at_lesson_times()
    {
        var w = await WorldAsync();
        var other = Guid.NewGuid();
        await AccessSeeder.AddToSchoolAsync(_factory.Services, w.TenantId, other, w.School, SchoolRole.Teacher);

        var refused = await w.Client(other).PutAsJsonAsync($"/api/classes/{w.ClassId}/attendance",
            new { date = Monday, start = "19:00:00" });
        Assert.Equal(HttpStatusCode.NotFound, refused.StatusCode);

        var wrongTime = await w.Client(w.Teacher).PutAsJsonAsync($"/api/classes/{w.ClassId}/attendance",
            new { date = Monday, start = "08:00:00" });
        await AssertCodeAsync(wrongTime, "Attendance.NoLessonAtThisTime");
    }

    [Fact]
    public async Task Report_counts_match_the_recorded_attendance_with_consecutive_absences()
    {
        var w = await WorldAsync();
        var teacher = w.Client(w.Teacher);
        foreach (var week in new[] { 0, 7, 14 })
            await teacher.PutAsJsonAsync($"/api/classes/{w.ClassId}/attendance",
                new { date = Monday.AddDays(-week), start = "19:00:00", absentStudentIds = week == 14 ? Array.Empty<Guid>() : new[] { w.Students[0] } });

        var report = (await teacher.GetFromJsonAsync<AttendanceReportDto>(
            $"/api/reports/attendance?from={Monday.AddDays(-20):yyyy-MM-dd}&to={Monday:yyyy-MM-dd}"))!;

        var missing = report.Students.Single(s => s.StudentId == w.Students[0]);
        Assert.Equal((3, 1, 2, 2), (missing.Lessons, missing.Present, missing.Absent, missing.ConsecutiveAbsences));
        var regular = report.Students.Single(s => s.StudentId == w.Students[1]);
        Assert.Equal((3, 1.0, 0), (regular.Lessons, regular.Rate, regular.ConsecutiveAbsences));
        Assert.Equal(3, report.Classes.Single().Lessons);
    }

    private sealed record World(ApiFactory Factory, Guid TenantId, string Host, Guid School, Guid Manager, Guid Teacher, Guid ClassId,
        Guid[] Students)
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
        var w = new World(_factory, tenant.Id, tenant.Hosts[0].Value, school.Id, manager, teacher, Guid.Empty, []);

        var level = await IdAsync(await w.Client(admin).PostAsJsonAsync("/api/levels",
            new { name = "Básico", isActive = true, competencies = Array.Empty<object>() }));
        var classId = await IdAsync(await w.Client(manager).PostAsJsonAsync("/api/classes", new
        {
            name = "Noite", teacherId = teacher, capacity = 10, levelId = level,
            schedules = new[] { new { weekday = 1, start = "19:00:00", end = "20:00:00" } }
        }));
        var students = new List<Guid>();
        foreach (var name in new[] { "Ana", "Bruno" })
            students.Add(await IdAsync(await w.Client(manager).PostAsJsonAsync("/api/students",
                new { student = new { fullName = name, guardianName = "Resp", specialAttention = false }, classGroupId = classId })));

        return w with { ClassId = classId, Students = students.ToArray() };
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
