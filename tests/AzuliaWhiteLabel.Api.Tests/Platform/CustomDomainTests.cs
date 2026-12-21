using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AzuliaWhiteLabel.Api.Tests.Infrastructure;
using AzuliaWhiteLabel.Application.Platform;
using AzuliaWhiteLabel.Domain.Common;
using AzuliaWhiteLabel.Domain.Tenants;
using Microsoft.Extensions.DependencyInjection;

namespace AzuliaWhiteLabel.Api.Tests.Platform;

/// <summary>Custom domains in the platform console (task 014), with the hosting provider faked.</summary>
[Collection(PostgresCollection.Name)]
public sealed class CustomDomainTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const string PlatformHost = "console.platform.test";

    private readonly FakeDomainHosting _hosting = new();
    private ApiFactory _factory = null!;
    private HttpClient _console = null!;

    public async Task InitializeAsync()
    {
        _factory = new ApiFactory(postgres) { TestServices = s => s.AddSingleton<IDomainHosting>(_hosting) };
        var admin = Guid.NewGuid();
        await AccessSeeder.MakePlatformAdminAsync(postgres.ConnectionString, admin);
        _console = _factory.ClientFor(PlatformHost, admin);
    }

    [Fact]
    public async Task A_verified_custom_domain_becomes_the_primary_address_of_the_client()
    {
        var tenant = await TenantSeeder.CreateAsync(_factory.Services, "Rede Mar");
        var platformHost = tenant.Hosts[0].Value;
        var domain = $"app.{Guid.NewGuid():N}.com.br";
        var url = $"/api/platform/tenants/{tenant.Id}/domains";

        var added = await PostAsync<CustomDomainStatusDto>(url, new { host = domain.ToUpperInvariant() });
        Assert.Equal((domain, false), (added.Host, added.Ready));
        Assert.Equal("CNAME", added.Records.Single().Type);
        Assert.Contains(domain, _hosting.Registered);

        var listed = (await _console.GetFromJsonAsync<List<TenantDomainDto>>(url))!;
        Assert.Equal(
            [new TenantDomainDto(platformHost, false, true, "serving"), new TenantDomainDto(domain, true, false, "pending")],
            listed);

        // Not verified yet: it cannot be the primary address.
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await _console.PostAsync($"{url}/{domain}/primary", null)).StatusCode);

        _hosting.Ready.Add(domain);
        var checkedStatus = await PostAsync<CustomDomainStatusDto>($"{url}/{domain}/check", null);
        Assert.True(checkedStatus.Ready);

        Assert.Equal(HttpStatusCode.NoContent, (await _console.PostAsync($"{url}/{domain}/primary", null)).StatusCode);

        // Both hosts serve the client; the frontend redirects to the primary one.
        foreach (var host in new[] { platformHost, domain })
        {
            var current = await _factory.ClientFor(host).GetFromJsonAsync<JsonElement>("/api/tenant");
            Assert.Equal(domain, current.GetProperty("primaryHost").GetString());
        }
    }

    [Fact]
    public async Task Removing_a_domain_unregisters_it_and_it_stops_resolving_at_once()
    {
        var tenant = await TenantSeeder.CreateAsync(_factory.Services, "Rede Coral");
        var domain = $"{Guid.NewGuid():N}.com.br";
        var url = $"/api/platform/tenants/{tenant.Id}/domains";
        await PostAsync<CustomDomainStatusDto>(url, new { host = domain });
        Assert.Equal(HttpStatusCode.OK, (await _factory.ClientFor(domain).GetAsync("/api/tenant")).StatusCode);

        Assert.Equal(HttpStatusCode.UnprocessableEntity,
            (await _console.DeleteAsync($"{url}/{tenant.Hosts[0].Value}")).StatusCode); // the primary stays
        Assert.Equal(HttpStatusCode.NoContent, (await _console.DeleteAsync($"{url}/{domain}")).StatusCode);

        Assert.DoesNotContain(domain, _hosting.Registered);
        Assert.Equal(HttpStatusCode.NotFound, (await _factory.ClientFor(domain).GetAsync("/api/tenant")).StatusCode);
    }

    [Fact]
    public async Task A_domain_belongs_to_a_single_client()
    {
        var first = await TenantSeeder.CreateAsync(_factory.Services, "Primeiro");
        var second = await TenantSeeder.CreateAsync(_factory.Services, "Segundo");

        var response = await _console.PostAsJsonAsync($"/api/platform/tenants/{second.Id}/domains", new { host = first.Hosts[0].Value });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.DoesNotContain(first.Hosts[0].Value, _hosting.Registered);
    }

    [Fact]
    public async Task A_domain_refused_by_the_provider_is_not_saved()
    {
        var tenant = await TenantSeeder.CreateAsync(_factory.Services, "Rede Azul");
        var domain = $"{Guid.NewGuid():N}.com.br";
        _hosting.Refused.Add(domain);
        var url = $"/api/platform/tenants/{tenant.Id}/domains";

        var response = await _console.PostAsJsonAsync(url, new { host = domain });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Single((await _console.GetFromJsonAsync<List<TenantDomainDto>>(url))!);
    }

    [Fact]
    public async Task Tenant_admins_do_not_manage_domains()
    {
        var tenant = await TenantSeeder.CreateAsync(_factory.Services, "Rede Sol");
        var tenantAdmin = Guid.NewGuid();
        await AccessSeeder.MakeTenantAdminAsync(_factory.Services, tenant.Id, tenantAdmin);

        var response = await _factory.ClientFor(tenant.Hosts[0].Value, tenantAdmin)
            .PostAsJsonAsync($"/api/platform/tenants/{tenant.Id}/domains", new { host = "invasor.com.br" });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    private async Task<T> PostAsync<T>(string url, object? body)
    {
        var response = body is null ? await _console.PostAsync(url, null) : await _console.PostAsJsonAsync(url, body);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<T>())!;
    }

    public async Task DisposeAsync() => await _factory.DisposeAsync();

    private sealed class FakeDomainHosting : IDomainHosting
    {
        public ConcurrentBag<string> Ready { get; } = [];
        public ConcurrentBag<string> Refused { get; } = [];
        public ConcurrentDictionary<string, bool> RegisteredSet { get; } = new();
        public IEnumerable<string> Registered => RegisteredSet.Keys;

        public Task<Result> AddAsync(HostName host, CancellationToken ct)
        {
            if (Refused.Contains(host.Value)) return Task.FromResult(Result.Failure(DomainHostingErrors.Rejected));
            RegisteredSet[host.Value] = true;
            return Task.FromResult(Result.Success());
        }

        public Task<Result<DomainHostingStatus>> CheckAsync(HostName host, CancellationToken ct)
            => Task.FromResult(Result.Success(new DomainHostingStatus(
                Ready.Contains(host.Value), [new DnsRecordDto("CNAME", host.Value, "cname.vercel-dns.com", "routing")])));

        public Task<Result> RemoveAsync(HostName host, CancellationToken ct)
        {
            RegisteredSet.TryRemove(host.Value, out _);
            return Task.FromResult(Result.Success());
        }
    }
}
