using System.Net;
using System.Net.Http.Json;
using AzuliaWhiteLabel.Api.Access;
using AzuliaWhiteLabel.Api.Tests.Infrastructure;
using AzuliaWhiteLabel.Application.Members;
using AzuliaWhiteLabel.Domain.Access;
using Npgsql;

namespace AzuliaWhiteLabel.Api.Tests.Members;

[Collection(PostgresCollection.Name)]
public sealed class TeamTests(PostgresFixture postgres) : IAsyncLifetime
{
    private ApiFactory _factory = null!;

    public Task InitializeAsync()
    {
        _factory = new ApiFactory(postgres);
        return Task.CompletedTask;
    }

    [Fact]
    public async Task Contact_data_of_the_team_is_shown_only_to_who_manages_it()
    {
        var (host, school, manager, teacher) = await SeedAsync();

        var asManager = await Client(host, manager, school).GetFromJsonAsync<List<TeamMemberDto>>("/api/team/members");
        var asTeacher = await Client(host, teacher, school).GetFromJsonAsync<List<TeamMemberDto>>("/api/team/members");

        Assert.Contains(asManager!, m => m.Email == $"prof-{teacher:N}@exemplo.com");
        Assert.All(asTeacher!, m => Assert.Null(m.Email));
    }

    [Fact]
    public async Task Deactivated_member_loses_the_school_at_once_and_role_changes_apply()
    {
        var (host, school, manager, teacher) = await SeedAsync();
        var managerClient = Client(host, manager, school);

        Assert.Equal(HttpStatusCode.NoContent, (await managerClient.PutAsJsonAsync($"/api/team/members/{teacher}/role",
            new { role = "coordinator", seesAllClasses = true })).StatusCode);
        var team = await managerClient.GetFromJsonAsync<List<TeamMemberDto>>("/api/team/members");
        Assert.Contains(team!, m => m.UserId == teacher && m.Role == "coordinator" && m.SeesAllClasses);

        Assert.Equal(HttpStatusCode.NoContent,
            (await managerClient.PostAsync($"/api/team/members/{teacher}/deactivate", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Client(host, teacher, school).GetAsync("/api/schools/current")).StatusCode);

        Assert.Equal(HttpStatusCode.UnprocessableEntity,
            (await managerClient.PostAsync($"/api/team/members/{manager}/deactivate", null)).StatusCode);
    }

    [Fact]
    public async Task Audiences_served_by_a_member_are_saved_and_must_belong_to_the_tenant()
    {
        var (host, school, manager, teacher) = await SeedAsync();
        var audience = Guid.NewGuid();
        await using (var db = new NpgsqlConnection(postgres.ConnectionString))
            await Dapper.SqlMapper.ExecuteAsync(db, """
                insert into audiences (id, tenant_id, name, order_index, created_at, updated_at)
                select @Id, tenant_id, 'Infantil', 1, now(), now() from schools where id = @School;
                """, new { Id = audience, School = school });
        var managerClient = Client(host, manager, school);

        Assert.Equal(HttpStatusCode.NoContent, (await managerClient.PutAsJsonAsync($"/api/team/members/{teacher}/audiences",
            new { audienceIds = new[] { audience } })).StatusCode);
        var team = await managerClient.GetFromJsonAsync<List<TeamMemberDto>>("/api/team/members");
        Assert.Equal([audience], team!.Single(m => m.UserId == teacher).AudienceIds);

        Assert.Equal(HttpStatusCode.BadRequest, (await managerClient.PutAsJsonAsync($"/api/team/members/{teacher}/audiences",
            new { audienceIds = new[] { Guid.NewGuid() } })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Client(host, teacher, school).PutAsJsonAsync($"/api/team/members/{teacher}/audiences",
            new { audienceIds = Array.Empty<Guid>() })).StatusCode);
    }

    private async Task<(string Host, Guid School, Guid Manager, Guid Teacher)> SeedAsync()
    {
        var tenant = await TenantSeeder.CreateAsync(_factory.Services, "Rede Azul");
        var school = await AccessSeeder.CreateSchoolAsync(_factory.Services, tenant.Id);
        var manager = Guid.NewGuid();
        var teacher = Guid.NewGuid();
        await AccessSeeder.AddToSchoolAsync(_factory.Services, tenant.Id, manager, school.Id, SchoolRole.Manager);
        await AccessSeeder.AddToSchoolAsync(_factory.Services, tenant.Id, teacher, school.Id, SchoolRole.Teacher);

        await using var connection = new NpgsqlConnection(postgres.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "insert into profiles (user_id, full_name, email, created_at, updated_at) values (@id, 'Prof', @email, now(), now())",
            connection);
        command.Parameters.AddWithValue("id", teacher);
        command.Parameters.AddWithValue("email", $"prof-{teacher:N}@exemplo.com");
        await command.ExecuteNonQueryAsync();

        return (tenant.Hosts[0].Value, school.Id, manager, teacher);
    }

    private HttpClient Client(string host, Guid userId, Guid schoolId)
    {
        var client = _factory.ClientFor(host, userId);
        client.DefaultRequestHeaders.Add(AccessPolicyExtensions.SchoolHeader, schoolId.ToString());
        return client;
    }

    public async Task DisposeAsync() => await _factory.DisposeAsync();
}
