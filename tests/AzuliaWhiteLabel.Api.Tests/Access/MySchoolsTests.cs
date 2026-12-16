using System.Net.Http.Json;
using AzuliaWhiteLabel.Api.Tests.Infrastructure;
using AzuliaWhiteLabel.Application.Access.Queries.GetMySchools;
using AzuliaWhiteLabel.Application.Members;
using AzuliaWhiteLabel.Domain.Access;
using Microsoft.Extensions.DependencyInjection;

namespace AzuliaWhiteLabel.Api.Tests.Access;

[Collection(PostgresCollection.Name)]
public sealed class MySchoolsTests(PostgresFixture postgres) : IAsyncLifetime
{
    private ApiFactory _factory = null!;

    public Task InitializeAsync()
    {
        _factory = new ApiFactory(postgres);
        return Task.CompletedTask;
    }

    [Fact]
    public async Task User_can_hold_different_roles_in_several_schools_of_the_same_tenant()
    {
        var tenant = await TenantSeeder.CreateAsync(_factory.Services, "Rede Azul");
        var north = await AccessSeeder.CreateSchoolAsync(_factory.Services, tenant.Id, "Unidade Norte");
        var south = await AccessSeeder.CreateSchoolAsync(_factory.Services, tenant.Id, "Unidade Sul");
        var userId = Guid.NewGuid();
        await AccessSeeder.AddToSchoolAsync(_factory.Services, tenant.Id, userId, north.Id, SchoolRole.Teacher);
        await AccessSeeder.AddToSchoolAsync(_factory.Services, tenant.Id, userId, south.Id, SchoolRole.Coordinator, seesAllClasses: true);

        var mine = await GetMySchoolsAsync(tenant.Hosts[0].Value, userId);

        Assert.False(mine.IsTenantAdmin);
        Assert.Collection(mine.Schools,
            s =>
            {
                Assert.Equal((north.Id, "teacher", false), (s.Id, s.Role, s.SeesAllClasses));
                Assert.DoesNotContain("viewStudentPrivateData", s.Permissions);
            },
            s =>
            {
                Assert.Equal((south.Id, "coordinator", true), (s.Id, s.Role, s.SeesAllClasses));
                Assert.Contains("viewStudentPrivateData", s.Permissions);
            });
    }

    [Fact]
    public async Task Paused_school_leaves_the_active_memberships()
    {
        var tenant = await TenantSeeder.CreateAsync(_factory.Services, "Rede Azul");
        var open = await AccessSeeder.CreateSchoolAsync(_factory.Services, tenant.Id);
        var paused = await AccessSeeder.CreateSchoolAsync(_factory.Services, tenant.Id);
        var userId = Guid.NewGuid();
        await AccessSeeder.AddToSchoolAsync(_factory.Services, tenant.Id, userId, open.Id, SchoolRole.Manager);
        await AccessSeeder.AddToSchoolAsync(_factory.Services, tenant.Id, userId, paused.Id, SchoolRole.Manager);

        await AccessSeeder.PauseSchoolAsync(_factory.Services, tenant.Id, paused.Id);
        var mine = await GetMySchoolsAsync(tenant.Hosts[0].Value, userId);

        Assert.Equal([open.Id], mine.Schools.Select(s => s.Id));
        Assert.True(mine.HasPausedSchools);
    }

    [Fact]
    public async Task Inactive_membership_is_not_listed()
    {
        var tenant = await TenantSeeder.CreateAsync(_factory.Services, "Rede Azul");
        var school = await AccessSeeder.CreateSchoolAsync(_factory.Services, tenant.Id);
        var userId = Guid.NewGuid();
        await AccessSeeder.AddToSchoolAsync(_factory.Services, tenant.Id, userId, school.Id, SchoolRole.Teacher);

        await AccessSeeder.InTenantAsync(_factory.Services, tenant.Id, async sp =>
        {
            var repository = sp.GetRequiredService<ITenantMemberRepository>();
            var member = (await repository.GetAsync(userId, default))!;
            member.LeaveSchool(school.Id, DateTimeOffset.UtcNow);
            await repository.UpdateAsync(member, default);
        });

        var mine = await GetMySchoolsAsync(tenant.Hosts[0].Value, userId);

        Assert.Empty(mine.Schools);
        Assert.False(mine.HasPausedSchools);
    }

    [Fact]
    public async Task Tenant_admin_reaches_every_school_of_the_tenant_only()
    {
        var tenant = await TenantSeeder.CreateAsync(_factory.Services, "Rede Azul");
        var other = await TenantSeeder.CreateAsync(_factory.Services, "Rede Coral");
        var first = await AccessSeeder.CreateSchoolAsync(_factory.Services, tenant.Id);
        var second = await AccessSeeder.CreateSchoolAsync(_factory.Services, tenant.Id);
        await AccessSeeder.CreateSchoolAsync(_factory.Services, other.Id);
        var adminId = Guid.NewGuid();
        await AccessSeeder.MakeTenantAdminAsync(_factory.Services, tenant.Id, adminId);

        var mine = await GetMySchoolsAsync(tenant.Hosts[0].Value, adminId);

        Assert.True(mine.IsTenantAdmin);
        Assert.Equal([first.Id, second.Id], mine.Schools.Select(s => s.Id).Order());
        Assert.All(mine.Schools, s => Assert.Equal("tenantAdmin", s.Role));
    }

    [Fact]
    public async Task Platform_admin_enters_any_tenant_without_membership()
    {
        var tenant = await TenantSeeder.CreateAsync(_factory.Services, "Rede Azul");
        var school = await AccessSeeder.CreateSchoolAsync(_factory.Services, tenant.Id);
        var adminId = Guid.NewGuid();
        await AccessSeeder.MakePlatformAdminAsync(postgres.ConnectionString, adminId);

        var mine = await GetMySchoolsAsync(tenant.Hosts[0].Value, adminId);

        Assert.True(mine.IsPlatformAdmin);
        Assert.Equal([(school.Id, "platformAdmin")], mine.Schools.Select(s => (s.Id, s.Role)));
    }

    private async Task<MySchoolsDto> GetMySchoolsAsync(string host, Guid userId)
        => (await _factory.ClientFor(host, userId).GetFromJsonAsync<MySchoolsDto>("/api/me/schools"))!;

    public async Task DisposeAsync() => await _factory.DisposeAsync();
}
