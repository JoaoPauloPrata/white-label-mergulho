using System.Net.Http.Json;
using System.Text.Json;
using AzuliaWhiteLabel.Api.Access;
using AzuliaWhiteLabel.Api.Tests.Infrastructure;
using AzuliaWhiteLabel.Application.Notifications;
using AzuliaWhiteLabel.Domain.Access;
using Microsoft.Extensions.DependencyInjection;

namespace AzuliaWhiteLabel.Api.Tests.Notifications;

/// <summary>Automatic alerts (task 111): each type, no duplicates on a second run, preferences honored.</summary>
[Collection(PostgresCollection.Name)]
public sealed class AlertJobTests(PostgresFixture postgres) : IAsyncLifetime
{
    private static readonly DateOnly Today = new(2026, 12, 15);

    private ApiFactory _factory = null!;

    public Task InitializeAsync()
    {
        _factory = new ApiFactory(postgres);
        return Task.CompletedTask;
    }

    [Fact]
    public async Task Daily_alerts_cover_each_type_once_and_honor_preferences()
    {
        var tenant = await TenantSeeder.CreateAsync(_factory.Services, "Rede Azul");
        var school = await AccessSeeder.CreateSchoolAsync(_factory.Services, tenant.Id);
        var (admin, manager, coordinator, teacher) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        await AccessSeeder.MakeTenantAdminAsync(_factory.Services, tenant.Id, admin);
        await AccessSeeder.AddToSchoolAsync(_factory.Services, tenant.Id, manager, school.Id, SchoolRole.Manager);
        await AccessSeeder.AddToSchoolAsync(_factory.Services, tenant.Id, coordinator, school.Id, SchoolRole.Coordinator);
        await AccessSeeder.AddToSchoolAsync(_factory.Services, tenant.Id, teacher, school.Id, SchoolRole.Teacher);
        HttpClient C(Guid u)
        {
            var c = _factory.ClientFor(tenant.Hosts[0].Value, u);
            c.DefaultRequestHeaders.Add(AccessPolicyExtensions.SchoolHeader, school.Id.ToString());
            return c;
        }

        var level = await IdAsync(await C(admin).PostAsJsonAsync("/api/levels", new { name = "Básico", isActive = true, competencies = Array.Empty<object>() }));
        var classId = await IdAsync(await C(manager).PostAsJsonAsync("/api/classes", new
        {
            name = "Seg", teacherId = teacher, capacity = 10, levelId = level,
            schedules = new[] { new { weekday = 1, start = "09:00:00", end = "10:00:00" } }
        }));
        var absent = await IdAsync(await C(manager).PostAsJsonAsync("/api/students",
            new { student = new { fullName = "Faltosa", guardianName = "R", specialAttention = false }, classGroupId = classId }));
        var waiting = (await C(manager).GetFromJsonAsync<List<JsonElement>>("/api/classes"))!
            .Single(c => c.GetProperty("holding").GetString() == "pendingDistribution").GetProperty("id").GetGuid();
        await C(manager).PostAsJsonAsync("/api/students",
            new { student = new { fullName = "Esperando", guardianName = "R", specialAttention = false }, classGroupId = waiting });
        foreach (var day in new[] { 14, 7, 0, -7 })
            await C(teacher).PutAsJsonAsync($"/api/classes/{classId}/attendance",
                new { date = new DateOnly(2026, 11, 30).AddDays(day), start = "09:00:00", absentStudentIds = new[] { absent } });
        await C(manager).PostAsJsonAsync("/api/school/evaluation-periods", new { name = "Semestre", startDate = "2026-07-01", endDate = "2026-12-20" });
        await C(manager).PutAsJsonAsync("/api/school/settings",
            new { teacherCanApproveEvaluations = false, notifications = new Dictionary<string, bool> { ["evaluationPeriodEnding"] = false } });
        var enrollment = (await C(manager).GetFromJsonAsync<JsonElement>($"/api/students/{absent}"))
            .GetProperty("enrollments")[0].GetProperty("id").GetGuid();
        Assert.Equal(System.Net.HttpStatusCode.NoContent, (await C(manager).PutAsJsonAsync(
            $"/api/students/{absent}/enrollments/{enrollment}/renewal", new { date = Today.AddDays(5) })).StatusCode);
        // Clear the event notifications of the setup.
        await C(coordinator).PostAsync("/api/notifications/read-all", null);

        for (var run = 0; run < 2; run++)
        {
            await using var scope = _factory.Services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<IAlertGenerator>().GenerateAsync(Today, DateTimeOffset.UtcNow, default);
        }

        var unread = (await C(coordinator).GetFromJsonAsync<List<NotificationDto>>("/api/notifications?unreadOnly=true&limit=100"))!;
        var types = unread.Select(n => n.Type).OrderBy(t => t).ToList();
        Assert.Equal(["consecutiveAbsences", "evaluationsMissing", "lowAttendance", "renewalDue", "studentsAwaitingAllocation"], types);
        Assert.Equal("5", unread.Single(n => n.Type == "renewalDue").Data["days"]);
        Assert.Equal("Faltosa", unread.Single(n => n.Type == "consecutiveAbsences").Data["name"]);
        Assert.Empty(await C(teacher).GetFromJsonAsync<List<NotificationDto>>("/api/notifications?unreadOnly=true") ?? []);
    }

    private static async Task<Guid> IdAsync(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    public async Task DisposeAsync() => await _factory.DisposeAsync();
}
