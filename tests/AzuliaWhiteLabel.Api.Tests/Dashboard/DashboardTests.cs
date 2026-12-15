using System.Net.Http.Json;
using System.Text.Json;
using AzuliaWhiteLabel.Api.Access;
using AzuliaWhiteLabel.Api.Tests.Infrastructure;
using AzuliaWhiteLabel.Application.Dashboard;
using AzuliaWhiteLabel.Domain.Access;

namespace AzuliaWhiteLabel.Api.Tests.Dashboard;

/// <summary>Dashboards (100–104): scope by role and network totals equal to the sum of the schools.</summary>
[Collection(PostgresCollection.Name)]
public sealed class DashboardTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const string Range = "from=2026-01-01&to=2026-12-31";

    private ApiFactory _factory = null!;

    public Task InitializeAsync()
    {
        _factory = new ApiFactory(postgres);
        return Task.CompletedTask;
    }

    [Fact]
    public async Task Each_role_sees_its_scope_and_the_network_adds_up()
    {
        var tenant = await TenantSeeder.CreateAsync(_factory.Services, "Rede Azul");
        var school = await AccessSeeder.CreateSchoolAsync(_factory.Services, tenant.Id);
        var other = await AccessSeeder.CreateSchoolAsync(_factory.Services, tenant.Id);
        var (admin, manager, coordinator, teacher) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        await AccessSeeder.MakeTenantAdminAsync(_factory.Services, tenant.Id, admin);
        await AccessSeeder.AddToSchoolAsync(_factory.Services, tenant.Id, manager, school.Id, SchoolRole.Manager);
        await AccessSeeder.AddToSchoolAsync(_factory.Services, tenant.Id, coordinator, school.Id, SchoolRole.Coordinator);
        await AccessSeeder.AddToSchoolAsync(_factory.Services, tenant.Id, teacher, school.Id, SchoolRole.Teacher);
        HttpClient C(Guid u, Guid s)
        {
            var c = _factory.ClientFor(tenant.Hosts[0].Value, u);
            c.DefaultRequestHeaders.Add(AccessPolicyExtensions.SchoolHeader, s.ToString());
            return c;
        }

        var level = await IdAsync(await C(admin, school.Id).PostAsJsonAsync("/api/levels", new { name = "Básico", isActive = true, competencies = Array.Empty<object>() }));
        async Task<Guid> Class(Guid s, Guid? t) => await IdAsync(await C(admin, s).PostAsJsonAsync("/api/classes", new
        {
            name = $"T{Guid.NewGuid():N}"[..8], teacherId = t, capacity = 10, levelId = level,
            schedules = new[] { new { weekday = 1, start = "09:00:00", end = "10:00:00" } }
        }));
        async Task Student(Guid s, Guid c) => await IdAsync(await C(admin, s).PostAsJsonAsync("/api/students",
            new { student = new { fullName = "Aluno", guardianName = "R", specialAttention = false }, classGroupId = c }));

        var mine = await Class(school.Id, teacher);
        var notMine = await Class(school.Id, null);
        await Student(school.Id, mine);
        await Student(school.Id, notMine);
        await Student(school.Id, notMine);
        await Student(other.Id, await Class(other.Id, null));

        var asManager = (await C(manager, school.Id).GetFromJsonAsync<SchoolDashboardDto>($"/api/dashboard/school?{Range}"))!;
        var asTeacher = (await C(teacher, school.Id).GetFromJsonAsync<SchoolDashboardDto>($"/api/dashboard/school?{Range}"))!;
        var asCoordinator = (await C(coordinator, school.Id).GetFromJsonAsync<SchoolDashboardDto>($"/api/dashboard/school?{Range}"))!;

        Assert.Equal((3, 2, 20, 3), (asManager.ActiveStudents, asManager.Classes, asManager.Capacity, asManager.Occupied));
        Assert.Equal((1, 1), (asTeacher.ActiveStudents, asTeacher.Classes));
        Assert.Empty(asTeacher.Teachers);
        Assert.Equal((0, 0), (asCoordinator.ActiveStudents, asCoordinator.Classes)); // supervises no class
        Assert.Single(asManager.Teachers);

        var network = (await C(admin, school.Id).GetFromJsonAsync<NetworkDashboardDto>($"/api/dashboard/network?{Range}"))!;
        Assert.Equal(4, network.Totals.ActiveStudents);
        Assert.Equal(network.Schools.Sum(s => s.ActiveStudents), network.Totals.ActiveStudents);
        Assert.Equal(network.Schools.Sum(s => s.Classes), network.Totals.Classes);
    }

    private static async Task<Guid> IdAsync(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    public async Task DisposeAsync() => await _factory.DisposeAsync();
}
