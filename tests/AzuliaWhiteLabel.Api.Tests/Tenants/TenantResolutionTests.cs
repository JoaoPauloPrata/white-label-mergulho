using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AzuliaWhiteLabel.Api.Tests.Infrastructure;
using AzuliaWhiteLabel.Application.Tenants.Queries.GetCurrentTenant;
using Microsoft.AspNetCore.Mvc.Testing;

namespace AzuliaWhiteLabel.Api.Tests.Tenants;

[Collection(PostgresCollection.Name)]
public sealed class TenantResolutionTests(PostgresFixture postgres) : IAsyncLifetime
{
    private ApiFactory _factory = null!;

    public Task InitializeAsync()
    {
        _factory = new ApiFactory(postgres);
        return Task.CompletedTask;
    }

    [Fact]
    public async Task Each_host_sees_only_its_own_tenant()
    {
        var blue = await TenantSeeder.CreateAsync(_factory.Services, "Escola Azul");
        var red = await TenantSeeder.CreateAsync(_factory.Services, "Escola Vermelha");

        var fromBlue = await GetCurrentTenantAsync(blue.Hosts[0].Value);
        var fromRed = await GetCurrentTenantAsync(red.Hosts[0].Value);

        Assert.Equal(new CurrentTenantDto(blue.Slug, "Escola Azul"), fromBlue);
        Assert.Equal(new CurrentTenantDto(red.Slug, "Escola Vermelha"), fromRed);
    }

    [Fact]
    public async Task Host_is_matched_case_insensitively()
    {
        var tenant = await TenantSeeder.CreateAsync(_factory.Services, "Escola Azul");

        var current = await GetCurrentTenantAsync(tenant.Hosts[0].Value.ToUpperInvariant());

        Assert.Equal(tenant.Slug, current.Slug);
    }

    [Fact]
    public async Task Unknown_host_is_404_with_catalog_message()
    {
        var response = await ClientFor(TenantSeeder.UniqueHost()).GetAsync("/api/tenant");

        await AssertProblemAsync(response, HttpStatusCode.NotFound, "Tenant.NotFound");
    }

    [Fact]
    public async Task Suspended_tenant_is_blocked_with_403()
    {
        var tenant = await TenantSeeder.CreateAsync(_factory.Services, "Escola Pausada", suspended: true);

        var response = await ClientFor(tenant.Hosts[0].Value).GetAsync("/api/tenant");

        await AssertProblemAsync(response, HttpStatusCode.Forbidden, "Tenant.Suspended");
    }

    [Theory]
    [InlineData("/health")]
    [InlineData("/openapi/v1.json")]
    public async Task Infrastructure_endpoints_work_without_a_tenant(string path)
    {
        var response = await ClientFor(TenantSeeder.UniqueHost()).GetAsync(path);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Tenant_cannot_be_chosen_by_query_string()
    {
        var blue = await TenantSeeder.CreateAsync(_factory.Services, "Escola Azul");
        var red = await TenantSeeder.CreateAsync(_factory.Services, "Escola Vermelha");

        var response = await ClientFor(blue.Hosts[0].Value)
            .GetFromJsonAsync<CurrentTenantDto>($"/api/tenant?tenantId={red.Id}&tenant={red.Slug}");

        Assert.Equal(blue.Slug, response!.Slug);
    }

    private HttpClient ClientFor(string host)
        => _factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri($"http://{host}") });

    private async Task<CurrentTenantDto> GetCurrentTenantAsync(string host)
        => (await ClientFor(host).GetFromJsonAsync<CurrentTenantDto>("/api/tenant"))!;

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(code, problem.RootElement.GetProperty("code").GetString());
        Assert.False(string.IsNullOrWhiteSpace(problem.RootElement.GetProperty("title").GetString()));
    }

    public async Task DisposeAsync() => await _factory.DisposeAsync();
}
