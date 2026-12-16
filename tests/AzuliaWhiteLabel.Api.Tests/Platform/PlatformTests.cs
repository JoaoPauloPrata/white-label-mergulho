using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AzuliaWhiteLabel.Api.Access;
using AzuliaWhiteLabel.Api.Tests.Infrastructure;
using AzuliaWhiteLabel.Application.Access.Queries.GetMySchools;
using AzuliaWhiteLabel.Application.Platform;

namespace AzuliaWhiteLabel.Api.Tests.Platform;

/// <summary>Provisioning (016) and platform console (017).</summary>
[Collection(PostgresCollection.Name)]
public sealed class PlatformTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const string PlatformHost = "console.platform.test";

    private ApiFactory _factory = null!;

    public Task InitializeAsync()
    {
        _factory = new ApiFactory(postgres);
        return Task.CompletedTask;
    }

    [Fact]
    public async Task Provisioned_client_opens_on_its_host_and_the_manager_joins_by_invitation()
    {
        var admin = Guid.NewGuid();
        await AccessSeeder.MakePlatformAdminAsync(postgres.ConnectionString, admin);
        var slug = $"rede-{Guid.NewGuid():N}"[..20];
        var host = $"{slug}.platform.test";
        var body = new
        {
            name = "Rede Mar", slug, host, schoolName = "Unidade Centro", managerName = "Gestora", managerEmail = $"{slug}@exemplo.com"
        };

        var response = await _factory.ClientFor(PlatformHost, admin).PostAsJsonAsync("/api/platform/tenants", body);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        var provisioned = (await response.Content.ReadFromJsonAsync<ProvisionedTenantDto>())!;

        var again = await _factory.ClientFor(PlatformHost, admin).PostAsJsonAsync("/api/platform/tenants", body);
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);

        var tenant = await _factory.ClientFor(host).GetFromJsonAsync<JsonElement>("/api/tenant");
        Assert.Equal("Rede Mar", tenant.GetProperty("branding").GetProperty("productName").GetString());

        Assert.Equal(HttpStatusCode.NoContent, (await _factory.ClientFor(host).PostAsJsonAsync("/api/signup/complete", new
        {
            email = $"{slug}@exemplo.com", code = provisioned.InvitationCode, fullName = "Gestora", cpf = "52998224725",
            birthDate = "1980-01-01", password = "senha-forte-1"
        })).StatusCode);
        var manager = _factory.Identity.IdOf($"{slug}@exemplo.com")!.Value;
        var mine = (await _factory.ClientFor(host, manager).GetFromJsonAsync<MySchoolsDto>("/api/me/schools"))!;
        Assert.Equal((provisioned.SchoolId, "manager"), (mine.Schools.Single().Id, mine.Schools.Single().Role));

        var client = _factory.ClientFor(host, manager);
        client.DefaultRequestHeaders.Add(AccessPolicyExtensions.SchoolHeader, provisioned.SchoolId.ToString());
        var classes = (await client.GetFromJsonAsync<List<JsonElement>>("/api/classes"))!;
        Assert.Equal(3, classes.Count(c => c.GetProperty("holding").ValueKind == JsonValueKind.String));
    }

    [Fact]
    public async Task Suspension_blocks_the_client_at_once_and_reactivation_restores_it()
    {
        var admin = Guid.NewGuid();
        await AccessSeeder.MakePlatformAdminAsync(postgres.ConnectionString, admin);
        var tenant = await TenantSeeder.CreateAsync(_factory.Services, "Rede Coral");
        var host = tenant.Hosts[0].Value;
        Assert.Equal(HttpStatusCode.OK, (await _factory.ClientFor(host).GetAsync("/api/tenant")).StatusCode);

        var console = _factory.ClientFor(PlatformHost, admin);
        Assert.Equal(HttpStatusCode.NoContent, (await console.PostAsync($"/api/platform/tenants/{tenant.Id}/suspend", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await _factory.ClientFor(host).GetAsync("/api/tenant")).StatusCode);

        var list = (await console.GetFromJsonAsync<List<TenantListItemDto>>($"/api/platform/tenants?search={tenant.Slug}"))!;
        Assert.Equal("suspended", list.Single().Status);

        await console.PostAsync($"/api/platform/tenants/{tenant.Id}/reactivate", null);
        Assert.Equal(HttpStatusCode.OK, (await _factory.ClientFor(host).GetAsync("/api/tenant")).StatusCode);
    }

    [Fact]
    public async Task Tenant_admins_do_not_reach_the_console()
    {
        var tenant = await TenantSeeder.CreateAsync(_factory.Services, "Rede Azul");
        var tenantAdmin = Guid.NewGuid();
        await AccessSeeder.MakeTenantAdminAsync(_factory.Services, tenant.Id, tenantAdmin);

        var response = await _factory.ClientFor(tenant.Hosts[0].Value, tenantAdmin).GetAsync("/api/platform/tenants");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _factory.ClientFor(PlatformHost).GetAsync("/api/platform/tenants")).StatusCode);
    }

    public async Task DisposeAsync() => await _factory.DisposeAsync();
}
