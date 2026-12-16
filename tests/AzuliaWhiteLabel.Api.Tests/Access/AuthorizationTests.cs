using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using AzuliaWhiteLabel.Api.Access;
using AzuliaWhiteLabel.Api.Tests.Infrastructure;
using AzuliaWhiteLabel.Application.Schools.Queries;
using AzuliaWhiteLabel.Domain.Access;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace AzuliaWhiteLabel.Api.Tests.Access;

/// <summary>
/// Impersonation suite (task 021): every role against every endpoint, between schools and between tenants.
/// The matrix tests read the endpoints' policies, so a new endpoint is covered as soon as it is mapped.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class AuthorizationTests(PostgresFixture postgres) : IAsyncLifetime
{
    private static readonly SchoolRole[] SchoolRoles = Enum.GetValues<SchoolRole>();

    private ApiFactory _factory = null!;

    public Task InitializeAsync()
    {
        _factory = new ApiFactory(postgres);
        return Task.CompletedTask;
    }

    [Fact]
    public void Every_endpoint_is_anonymous_or_declares_an_access_policy()
    {
        var offenders = Endpoints()
            .Where(e => e.Metadata.GetMetadata<IAllowAnonymous>() is null && e.Metadata.GetMetadata<AccessPolicy>() is null)
            .Select(e => e.DisplayName)
            .ToList();

        Assert.True(offenders.Count == 0, $"Endpoints without access policy: {string.Join("; ", offenders)}");
    }

    [Fact]
    public async Task School_endpoints_follow_the_permission_matrix_for_every_role()
    {
        var (host, schoolId, users) = await SeedSchoolWithEveryRoleAsync();
        var failures = new List<string>();

        foreach (var endpoint in Endpoints().Where(e => e.Metadata.GetMetadata<AccessPolicy>() is SchoolPolicy))
        {
            var permission = endpoint.Metadata.GetMetadata<SchoolPolicy>()!.Permission;
            foreach (var (role, userId) in users)
            {
                var allowed = permission is null || RolePermissions.Has(role, permission.Value);
                var code = await CallAsync(endpoint, host, userId, schoolId);

                if (allowed == (code == AccessErrors.PermissionDenied.Code))
                    failures.Add($"{endpoint.DisplayName} as {role}: got {code ?? "success"}");
            }
        }

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    [Fact]
    public async Task Tenant_admin_endpoints_refuse_every_school_role()
    {
        var (host, schoolId, users) = await SeedSchoolWithEveryRoleAsync();
        var failures = new List<string>();

        foreach (var endpoint in Endpoints().Where(e => e.Metadata.GetMetadata<AccessPolicy>() is TenantAdminPolicy))
        {
            foreach (var (role, userId) in users)
            {
                var code = await CallAsync(endpoint, host, userId, schoolId);
                var refused = code == AccessErrors.TenantAdminRequired.Code;
                if (refused == (role == Role.TenantAdmin))
                    failures.Add($"{endpoint.DisplayName} as {role}: got {code ?? "success"}");
            }
        }

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    [Fact]
    public async Task Platform_admin_endpoints_refuse_tenant_admins()
    {
        var (host, schoolId, users) = await SeedSchoolWithEveryRoleAsync();
        var platformAdmin = Guid.NewGuid();
        await AccessSeeder.MakePlatformAdminAsync(postgres.ConnectionString, platformAdmin);

        foreach (var endpoint in Endpoints().Where(e => e.Metadata.GetMetadata<AccessPolicy>() is PlatformAdminPolicy))
        {
            Assert.Equal(AccessErrors.PlatformAdminRequired.Code,
                await CallAsync(endpoint, host, users[Role.TenantAdmin], schoolId));
            Assert.NotEqual(AccessErrors.PlatformAdminRequired.Code,
                await CallAsync(endpoint, host, platformAdmin, schoolId));
        }
    }

    [Fact]
    public async Task School_scope_is_checked_against_the_memberships()
    {
        var tenant = await TenantSeeder.CreateAsync(_factory.Services, "Rede Azul");
        var other = await TenantSeeder.CreateAsync(_factory.Services, "Rede Coral");
        var mine = await AccessSeeder.CreateSchoolAsync(_factory.Services, tenant.Id);
        var sibling = await AccessSeeder.CreateSchoolAsync(_factory.Services, tenant.Id);
        var foreign = await AccessSeeder.CreateSchoolAsync(_factory.Services, other.Id);
        var teacher = Guid.NewGuid();
        await AccessSeeder.AddToSchoolAsync(_factory.Services, tenant.Id, teacher, mine.Id, SchoolRole.Teacher);
        var client = _factory.ClientFor(tenant.Hosts[0].Value, teacher);

        Assert.Equal(HttpStatusCode.OK, (await GetCurrentSchoolAsync(client, mine.Id)).StatusCode);
        await AssertCodeAsync(await GetCurrentSchoolAsync(client, sibling.Id), HttpStatusCode.Forbidden, "Access.SchoolForbidden");
        await AssertCodeAsync(await GetCurrentSchoolAsync(client, foreign.Id), HttpStatusCode.Forbidden, "Access.SchoolForbidden");
        await AssertCodeAsync(await GetCurrentSchoolAsync(client, null), HttpStatusCode.BadRequest, "Access.SchoolRequired");
    }

    [Fact]
    public async Task Pausing_a_school_blocks_its_members_at_once_and_keeps_their_other_schools()
    {
        var tenant = await TenantSeeder.CreateAsync(_factory.Services, "Rede Azul");
        var host = tenant.Hosts[0].Value;
        var paused = await AccessSeeder.CreateSchoolAsync(_factory.Services, tenant.Id);
        var open = await AccessSeeder.CreateSchoolAsync(_factory.Services, tenant.Id);
        var manager = Guid.NewGuid();
        var admin = Guid.NewGuid();
        await AccessSeeder.AddToSchoolAsync(_factory.Services, tenant.Id, manager, paused.Id, SchoolRole.Manager);
        await AccessSeeder.AddToSchoolAsync(_factory.Services, tenant.Id, manager, open.Id, SchoolRole.Teacher);
        await AccessSeeder.MakeTenantAdminAsync(_factory.Services, tenant.Id, admin);
        var managerClient = _factory.ClientFor(host, manager);

        Assert.Equal(HttpStatusCode.OK, (await GetCurrentSchoolAsync(managerClient, paused.Id)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,
            (await _factory.ClientFor(host, admin).PostAsync($"/api/schools/{paused.Id}/pause", null)).StatusCode);

        await AssertCodeAsync(await GetCurrentSchoolAsync(managerClient, paused.Id), HttpStatusCode.Forbidden, "Access.SchoolPaused");
        Assert.Equal(HttpStatusCode.OK, (await GetCurrentSchoolAsync(managerClient, open.Id)).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent,
            (await _factory.ClientFor(host, admin).PostAsync($"/api/schools/{paused.Id}/resume", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await GetCurrentSchoolAsync(managerClient, paused.Id)).StatusCode);
    }

    [Fact]
    public async Task Tenant_admin_manages_only_the_schools_of_the_own_tenant()
    {
        var tenant = await TenantSeeder.CreateAsync(_factory.Services, "Rede Azul");
        var other = await TenantSeeder.CreateAsync(_factory.Services, "Rede Coral");
        var foreign = await AccessSeeder.CreateSchoolAsync(_factory.Services, other.Id, "Coral Centro");
        var admin = Guid.NewGuid();
        await AccessSeeder.MakeTenantAdminAsync(_factory.Services, tenant.Id, admin);
        var client = _factory.ClientFor(tenant.Hosts[0].Value, admin);

        var created = await client.PostAsJsonAsync("/api/schools",
            new { name = "Azul Centro", city = "Santos", state = "sp", zipCode = "11010-000", licensed = false });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        var list = (await client.GetFromJsonAsync<List<SchoolListItemDto>>("/api/schools"))!;
        Assert.Equal(["Azul Centro"], list.Select(s => s.Name));
        Assert.Equal("SP", list[0].State);

        await AssertCodeAsync(await client.PostAsync($"/api/schools/{foreign.Id}/pause", null),
            HttpStatusCode.NotFound, "School.NotFound");
        await AssertCodeAsync(
            await client.PostAsJsonAsync("/api/schools", new { name = "azul centro", licensed = false }),
            HttpStatusCode.Conflict, "School.NameAlreadyUsed");
        await AssertCodeAsync(await _factory.ClientFor(other.Hosts[0].Value, admin).GetAsync("/api/schools"),
            HttpStatusCode.Forbidden, "Auth.NotTenantMember");
    }

    private async Task<(string Host, Guid SchoolId, Dictionary<Role, Guid> Users)> SeedSchoolWithEveryRoleAsync()
    {
        var tenant = await TenantSeeder.CreateAsync(_factory.Services, "Rede Azul");
        var school = await AccessSeeder.CreateSchoolAsync(_factory.Services, tenant.Id);
        var users = new Dictionary<Role, Guid>();

        foreach (var role in SchoolRoles)
        {
            var userId = Guid.NewGuid();
            await AccessSeeder.AddToSchoolAsync(_factory.Services, tenant.Id, userId, school.Id, role);
            users[role.ToRole()] = userId;
        }

        var admin = Guid.NewGuid();
        await AccessSeeder.MakeTenantAdminAsync(_factory.Services, tenant.Id, admin);
        users[Role.TenantAdmin] = admin;

        return (tenant.Hosts[0].Value, school.Id, users);
    }

    /// <summary>Calls the endpoint with placeholder route values and an empty body; returns the error code, if any.</summary>
    private async Task<string?> CallAsync(RouteEndpoint endpoint, string host, Guid userId, Guid schoolId)
    {
        var path = "/" + string.Join('/', endpoint.RoutePattern.PathSegments.Select(segment =>
            string.Concat(segment.Parts.Select(part => part switch
            {
                Microsoft.AspNetCore.Routing.Patterns.RoutePatternLiteralPart literal => literal.Content ?? string.Empty,
                Microsoft.AspNetCore.Routing.Patterns.RoutePatternParameterPart => Guid.NewGuid().ToString(),
                _ => string.Empty
            }))));

        var method = endpoint.Metadata.GetMetadata<Microsoft.AspNetCore.Routing.HttpMethodMetadata>()?.HttpMethods[0] ?? "GET";
        using var request = new HttpRequestMessage(new HttpMethod(method), path);
        request.Headers.Add(AccessPolicyExtensions.SchoolHeader, schoolId.ToString());
        if (method is not "GET" and not "DELETE")
        {
            // Endpoints that accept only a form (uploads) are refused by routing (415) with any other body.
            var acceptsForm = endpoint.Metadata.GetMetadata<Microsoft.AspNetCore.Http.Metadata.IAcceptsMetadata>()
                ?.ContentTypes.Any(t => t.StartsWith("multipart/", StringComparison.Ordinal)) == true;
            request.Content = acceptsForm
                ? new MultipartFormDataContent { { new ByteArrayContent([1]), "file", "file.bin" } }
                : new StringContent("{}", Encoding.UTF8, "application/json");
        }

        var response = await _factory.ClientFor(host, userId).SendAsync(request);
        if (response.IsSuccessStatusCode) return null;

        var body = await response.Content.ReadAsStringAsync();
        if (string.IsNullOrWhiteSpace(body)) return $"HTTP {(int)response.StatusCode}";
        using var problem = JsonDocument.Parse(body);
        return problem.RootElement.TryGetProperty("code", out var code) ? code.GetString() : $"HTTP {(int)response.StatusCode}";
    }

    private static Task<HttpResponseMessage> GetCurrentSchoolAsync(HttpClient client, Guid? schoolId)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, "/api/schools/current");
        if (schoolId is not null) request.Headers.Add(AccessPolicyExtensions.SchoolHeader, schoolId.ToString());
        return client.SendAsync(request);
    }

    private static async Task AssertCodeAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(code, problem.RootElement.GetProperty("code").GetString());
    }

    private List<RouteEndpoint> Endpoints() => _factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
        .OfType<RouteEndpoint>()
        .Where(e => e.RoutePattern.RawText?.StartsWith("/api", StringComparison.Ordinal) == true)
        .ToList();

    public async Task DisposeAsync() => await _factory.DisposeAsync();
}
