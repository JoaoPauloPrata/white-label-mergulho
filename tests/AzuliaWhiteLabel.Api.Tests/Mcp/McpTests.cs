using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using AzuliaWhiteLabel.Api.Mcp;
using AzuliaWhiteLabel.Api.Tests.Infrastructure;
using AzuliaWhiteLabel.Domain.Access;

namespace AzuliaWhiteLabel.Api.Tests.Mcp;

[Collection(PostgresCollection.Name)]
public sealed class McpTests(PostgresFixture postgres) : IAsyncLifetime
{
    private ApiFactory _factory = null!;

    public Task InitializeAsync()
    {
        _factory = new ApiFactory(postgres);
        return Task.CompletedTask;
    }

    [Fact]
    public async Task Token_acts_as_the_user_only_on_its_own_tenant_and_stops_when_revoked()
    {
        var (host, admin) = await TenantWithAdminAsync("Rede Azul");
        var (otherHost, _) = await TenantWithAdminAsync("Rede Coral");
        var session = _factory.ClientFor(host, admin);
        var (id, token) = await CreateTokenAsync(session);

        Assert.Equal(HttpStatusCode.OK, (await _factory.ClientFor(host, token: token).GetAsync("/api/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await _factory.ClientFor(otherHost, token: token).GetAsync("/api/me")).StatusCode);

        // A token cannot manage tokens (a leaked one cannot extend itself).
        var fromToken = await _factory.ClientFor(host, token: token).PostAsJsonAsync("/api/me/tokens", new { name = "x", validityDays = 7 });
        await AssertCodeAsync(fromToken, HttpStatusCode.Forbidden, "AccessToken.SessionRequired");

        var listed = await session.GetFromJsonAsync<JsonArray>("/api/me/tokens");
        Assert.Single(listed!);
        Assert.DoesNotContain(token, listed!.ToJsonString());

        Assert.Equal(HttpStatusCode.NoContent, (await session.DeleteAsync($"/api/me/tokens/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _factory.ClientFor(host, token: token).GetAsync("/api/me")).StatusCode);
    }

    [Fact]
    public async Task Token_validity_must_come_from_the_list()
    {
        var (host, admin) = await TenantWithAdminAsync("Rede Azul");

        var response = await _factory.ClientFor(host, admin).PostAsJsonAsync("/api/me/tokens", new { name = "Claude", validityDays = 5000 });

        await AssertCodeAsync(response, HttpStatusCode.BadRequest, "AccessToken.ValidityInvalid");
    }

    [Fact]
    public async Task Mcp_requires_a_credential()
    {
        var (host, _) = await TenantWithAdminAsync("Rede Azul");

        var response = await _factory.ClientFor(host).PostAsync(McpSetup.Route, JsonRpc("tools/list", null));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Mcp_lists_the_brand_and_generic_tools()
    {
        var (host, admin) = await TenantWithAdminAsync("Rede Azul");
        var (_, token) = await CreateTokenAsync(_factory.ClientFor(host, admin));

        var result = await RpcAsync(host, token, "tools/list", null);

        var names = result["tools"]!.AsArray().Select(t => t!["name"]!.GetValue<string>()).ToHashSet();
        Assert.Superset(new HashSet<string>
        {
            "get_my_context", "list_api_operations", "call_api", "get_branding", "update_brand_identity",
            "set_module_labels", "set_terms", "upload_brand_asset", "remove_brand_asset"
        }, names);
    }

    [Fact]
    public async Task Changing_a_color_through_mcp_keeps_labels_and_terms()
    {
        var (host, admin) = await TenantWithAdminAsync("Rede Azul");
        var (_, token) = await CreateTokenAsync(_factory.ClientFor(host, admin));

        await CallToolAsync(host, token, "set_module_labels", new JsonObject { ["labels"] = new JsonObject { ["students"] = "Tripulantes" } });
        await CallToolAsync(host, token, "set_terms", new JsonObject
        {
            ["terms"] = new JsonObject { ["classGroup"] = new JsonObject { ["singular"] = "grupo", ["plural"] = "grupos", ["gender"] = "masculine" } }
        });
        var result = await CallToolAsync(host, token, "update_brand_identity", new JsonObject
        {
            ["primaryColor"] = "#0B4F94", ["sidebarColor"] = "#0a3d73"
        });
        Assert.NotEqual(true, result["isError"]?.GetValue<bool>());

        var branding = (await _factory.ClientFor(host).GetFromJsonAsync<JsonObject>("/api/tenant"))!["branding"]!;
        Assert.Equal("#0b4f94", branding["theme"]!["primary"]!.GetValue<string>());
        Assert.Equal("#ffffff", branding["theme"]!["sidebarForeground"]!.GetValue<string>());
        Assert.Equal("Tripulantes", branding["moduleLabels"]!["students"]!.GetValue<string>());
        Assert.Equal("grupo", branding["terms"]!["classGroup"]!["singular"]!.GetValue<string>());
    }

    [Fact]
    public async Task Mcp_cannot_do_what_the_user_cannot()
    {
        var tenant = await TenantSeeder.CreateAsync(_factory.Services, "Rede Azul");
        var school = await AccessSeeder.CreateSchoolAsync(_factory.Services, tenant.Id);
        var teacher = Guid.NewGuid();
        await AccessSeeder.AddToSchoolAsync(_factory.Services, tenant.Id, teacher, school.Id, SchoolRole.Teacher);
        var host = tenant.Hosts[0].Value;
        var (_, token) = await CreateTokenAsync(_factory.ClientFor(host, teacher));

        var result = await CallToolAsync(host, token, "update_brand_identity", new JsonObject { ["primaryColor"] = "#0b4f94" });

        Assert.True(result["isError"]!.GetValue<bool>());
        Assert.Contains("Access.TenantAdminRequired", Text(result));
    }

    [Fact]
    public async Task Generic_tools_list_operations_and_call_them_but_never_token_management()
    {
        var (host, admin) = await TenantWithAdminAsync("Rede Azul");
        var (_, token) = await CreateTokenAsync(_factory.ClientFor(host, admin));

        var catalog = Text(await CallToolAsync(host, token, "list_api_operations", new JsonObject()));
        Assert.Contains("PUT /api/tenant/branding", catalog);
        Assert.DoesNotContain("/api/me/tokens", catalog);
        Assert.DoesNotContain("/api/mcp", catalog);

        var me = await CallToolAsync(host, token, "call_api", new JsonObject { ["method"] = "GET", ["path"] = "/api/me" });
        Assert.StartsWith("HTTP 200", Text(me));

        var blocked = await CallToolAsync(host, token, "call_api", new JsonObject { ["method"] = "POST", ["path"] = "/api/me/tokens" });
        Assert.True(blocked["isError"]!.GetValue<bool>());
    }

    [Theory]
    [InlineData("127.0.0.1", false)]
    [InlineData("10.1.2.3", false)]
    [InlineData("172.16.0.1", false)]
    [InlineData("192.168.0.10", false)]
    [InlineData("169.254.169.254", false)]
    [InlineData("::1", false)]
    [InlineData("fdaa::3", false)]
    [InlineData("8.8.8.8", true)]
    [InlineData("2606:4700::1111", true)]
    public void Image_download_reaches_only_public_addresses(string address, bool allowed)
        => Assert.Equal(allowed, SafeImageDownloader.IsPublic(IPAddress.Parse(address)));

    private async Task<(Guid Id, string Token)> CreateTokenAsync(HttpClient session)
    {
        var response = await session.PostAsJsonAsync("/api/me/tokens", new { name = "Claude Code", validityDays = 30 });
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, body);
        var created = JsonNode.Parse(body)!;
        return (created["id"]!.GetValue<Guid>(), created["token"]!.GetValue<string>());
    }

    private Task<JsonNode> CallToolAsync(string host, string token, string name, JsonObject arguments)
        => RpcAsync(host, token, "tools/call", new JsonObject { ["name"] = name, ["arguments"] = arguments });

    private async Task<JsonNode> RpcAsync(string host, string token, string method, JsonObject? parameters)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, McpSetup.Route) { Content = JsonRpc(method, parameters) };
        request.Headers.Accept.ParseAdd("application/json");
        request.Headers.Accept.ParseAdd("text/event-stream");
        var response = await _factory.ClientFor(host, token: token).SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{response.StatusCode}: {body}");

        // Streamable HTTP answers as JSON or as an SSE stream with the JSON-RPC message in a data line.
        var json = body.TrimStart().StartsWith('{')
            ? body
            : body.Split('\n').Where(l => l.StartsWith("data:")).Select(l => l["data:".Length..].Trim()).Last();
        var message = JsonNode.Parse(json)!;
        Assert.True(message["error"] is null, message.ToJsonString());
        return message["result"]!;
    }

    private static StringContent JsonRpc(string method, JsonObject? parameters)
    {
        var content = new StringContent(new JsonObject
        {
            ["jsonrpc"] = "2.0", ["id"] = 1, ["method"] = method, ["params"] = parameters ?? new JsonObject()
        }.ToJsonString(), Encoding.UTF8, "application/json");
        return content;
    }

    private static string Text(JsonNode result)
        => string.Join("\n", result["content"]!.AsArray().Select(c => c!["text"]?.GetValue<string>()));

    private async Task<(string Host, Guid Admin)> TenantWithAdminAsync(string name)
    {
        var tenant = await TenantSeeder.CreateAsync(_factory.Services, name);
        var admin = Guid.NewGuid();
        await AccessSeeder.MakeTenantAdminAsync(_factory.Services, tenant.Id, admin);
        return (tenant.Hosts[0].Value, admin);
    }

    private static async Task AssertCodeAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(status == response.StatusCode, $"{response.StatusCode}: {body}");
        using var problem = JsonDocument.Parse(body);
        Assert.Equal(code, problem.RootElement.GetProperty("code").GetString());
    }

    public async Task DisposeAsync() => await _factory.DisposeAsync();
}
