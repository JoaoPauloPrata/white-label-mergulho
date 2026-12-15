using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AzuliaWhiteLabel.Api.Access;
using AzuliaWhiteLabel.Api.Tests.Infrastructure;
using AzuliaWhiteLabel.Application.Notifications;
using AzuliaWhiteLabel.Domain.Access;

namespace AzuliaWhiteLabel.Api.Tests.Notifications;

/// <summary>Notifications from events (110), honoring the school preferences (030).</summary>
[Collection(PostgresCollection.Name)]
public sealed class NotificationTests(PostgresFixture postgres) : IAsyncLifetime
{
    private ApiFactory _factory = null!;

    public Task InitializeAsync()
    {
        _factory = new ApiFactory(postgres);
        return Task.CompletedTask;
    }

    [Fact]
    public async Task Event_notifies_the_management_and_disabled_types_are_not_created()
    {
        var (host, school, manager, coordinator) = await SeedAsync();
        var managerClient = Client(host, manager, school);
        var classes = await managerClient.GetFromJsonAsync<List<JsonElement>>("/api/classes");
        var waiting = classes!.Single(c => c.GetProperty("holding").GetString() == "pendingDistribution").GetProperty("id").GetGuid();

        await managerClient.PostAsJsonAsync("/api/students",
            new { student = new { fullName = "Ana", guardianName = "Resp", specialAttention = false }, classGroupId = waiting });

        var coordinatorClient = Client(host, coordinator, school);
        Assert.Equal(1, await coordinatorClient.GetFromJsonAsync<int>("/api/notifications/unread-count"));
        Assert.Equal(0, await managerClient.GetFromJsonAsync<int>("/api/notifications/unread-count")); // the author is not notified
        var list = (await coordinatorClient.GetFromJsonAsync<List<NotificationDto>>("/api/notifications"))!;
        Assert.Equal(("studentCreated", "Ana"), (list[0].Type, list[0].Data["name"]));

        // Someone else cannot mark it; the owner can.
        Assert.Equal(HttpStatusCode.NotFound, (await managerClient.PostAsync($"/api/notifications/{list[0].Id}/read", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await coordinatorClient.PostAsync($"/api/notifications/{list[0].Id}/read", null)).StatusCode);
        Assert.Equal(0, await coordinatorClient.GetFromJsonAsync<int>("/api/notifications/unread-count"));

        await managerClient.PutAsJsonAsync("/api/school/settings", new
        {
            teacherCanApproveEvaluations = false, notifications = new Dictionary<string, bool> { ["studentCreated"] = false }
        });
        await managerClient.PostAsJsonAsync("/api/students",
            new { student = new { fullName = "Bruno", guardianName = "Resp", specialAttention = false }, classGroupId = waiting });
        Assert.Equal(0, await coordinatorClient.GetFromJsonAsync<int>("/api/notifications/unread-count"));
    }

    [Fact]
    public async Task No_endpoint_creates_a_notification()
    {
        var (host, school, manager, _) = await SeedAsync();
        var response = await Client(host, manager, school).PostAsJsonAsync("/api/notifications", new { type = "x" });
        Assert.Equal(HttpStatusCode.MethodNotAllowed, response.StatusCode);
    }

    private async Task<(string Host, Guid School, Guid Manager, Guid Coordinator)> SeedAsync()
    {
        var tenant = await TenantSeeder.CreateAsync(_factory.Services, "Rede Azul");
        var school = await AccessSeeder.CreateSchoolAsync(_factory.Services, tenant.Id);
        var (manager, coordinator) = (Guid.NewGuid(), Guid.NewGuid());
        await AccessSeeder.AddToSchoolAsync(_factory.Services, tenant.Id, manager, school.Id, SchoolRole.Manager);
        await AccessSeeder.AddToSchoolAsync(_factory.Services, tenant.Id, coordinator, school.Id, SchoolRole.Coordinator);
        return (tenant.Hosts[0].Value, school.Id, manager, coordinator);
    }

    private HttpClient Client(string host, Guid user, Guid school)
    {
        var client = _factory.ClientFor(host, user);
        client.DefaultRequestHeaders.Add(AccessPolicyExtensions.SchoolHeader, school.ToString());
        return client;
    }

    public async Task DisposeAsync() => await _factory.DisposeAsync();
}
