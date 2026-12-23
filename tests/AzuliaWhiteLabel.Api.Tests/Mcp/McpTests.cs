using System.Net;
using System.Net.Http.Json;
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
        var (id, token) = await McpTestClient.CreateTokenAsync(session);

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

        var response = await _factory.ClientFor(host).PostAsync(McpSetup.Route, McpTestClient.JsonRpc("tools/list", null));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Mcp_lists_the_brand_and_generic_tools()
    {
        var (host, admin) = await TenantWithAdminAsync("Rede Azul");
        var (_, token) = await McpTestClient.CreateTokenAsync(_factory.ClientFor(host, admin));

        var result = await RpcAsync(host, token, "tools/list", null);

        var names = result["tools"]!.AsArray().Select(t => t!["name"]!.GetValue<string>()).ToHashSet();
        Assert.Superset(new HashSet<string>
        {
            "get_my_context", "list_api_operations", "call_api", "get_branding", "update_brand_identity",
            "set_module_labels", "set_terms", "upload_brand_asset", "remove_brand_asset", "get_brand_asset_specs"
        }, names);
    }

    [Fact]
    public async Task Changing_a_color_through_mcp_keeps_labels_and_terms()
    {
        var (host, admin) = await TenantWithAdminAsync("Rede Azul");
        var (_, token) = await McpTestClient.CreateTokenAsync(_factory.ClientFor(host, admin));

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
        var (_, token) = await McpTestClient.CreateTokenAsync(_factory.ClientFor(host, teacher));

        var result = await CallToolAsync(host, token, "update_brand_identity", new JsonObject { ["primaryColor"] = "#0b4f94" });

        Assert.True(result["isError"]!.GetValue<bool>());
        Assert.Contains("Access.TenantAdminRequired", McpTestClient.Text(result));
    }

    [Fact]
    public async Task Generic_tools_list_operations_and_call_them_but_never_token_management()
    {
        var (host, admin) = await TenantWithAdminAsync("Rede Azul");
        var (_, token) = await McpTestClient.CreateTokenAsync(_factory.ClientFor(host, admin));

        var catalog = McpTestClient.Text(await CallToolAsync(host, token, "list_api_operations", new JsonObject()));
        Assert.Contains("PUT /api/tenant/branding", catalog);
        Assert.DoesNotContain("/api/me/tokens", catalog);
        Assert.DoesNotContain("/api/mcp", catalog);

        var me = await CallToolAsync(host, token, "call_api", new JsonObject { ["method"] = "GET", ["path"] = "/api/me" });
        Assert.StartsWith("HTTP 200", McpTestClient.Text(me));

        var blocked = await CallToolAsync(host, token, "call_api", new JsonObject { ["method"] = "POST", ["path"] = "/api/me/tokens" });
        Assert.True(blocked["isError"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Brand_image_specs_use_the_brand_colors_and_the_upload_reviews_the_size()
    {
        var (host, admin) = await TenantWithAdminAsync("Rede Azul");
        var (_, token) = await McpTestClient.CreateTokenAsync(_factory.ClientFor(host, admin));
        await CallToolAsync(host, token, "update_brand_identity", new JsonObject { ["primaryColor"] = "#0B4F94" });

        var all = McpTestClient.Json(await CallToolAsync(host, token, "get_brand_asset_specs", new JsonObject()));
        Assert.Equal(["logo", "favicon", "loginImage"], all["specs"]!.AsArray().Select(s => s!["asset"]!.GetValue<string>()));
        var favicon = McpTestClient.Json(await CallToolAsync(host, token, "get_brand_asset_specs", new JsonObject { ["asset"] = "favicon" }));
        Assert.Equal("512×512 px", favicon["specs"]![0]!["recommendedPixels"]!.GetValue<string>());
        Assert.Contains("#0b4f94", favicon["specs"]![0]!["generationPrompt"]!.GetValue<string>());

        var upload = await CallToolAsync(host, token, "upload_brand_asset", new JsonObject
        {
            ["asset"] = "favicon", ["imageBase64"] = Convert.ToBase64String(PngHeader(64, 32)), ["fileName"] = "icon.png"
        });
        var text = McpTestClient.Text(upload);
        Assert.NotEqual(true, upload["isError"]?.GetValue<bool>());
        Assert.Contains("64×32 px", text);
        Assert.Contains("não é quadrado", text);
    }

    [Fact]
    public void Image_size_is_read_from_png_jpeg_and_webp_headers()
    {
        byte[] jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x04, 0x00, 0x00, 0xFF, 0xC0, 0x00, 0x11, 0x08, 0x07, 0xD0, 0x06, 0x40, 0x03, 0x00, 0x00];
        byte[] webp = [.. "RIFF"u8, 0, 0, 0, 0, .. "WEBP"u8, .. "VP8X"u8, 10, 0, 0, 0, 0, 0, 0, 0, 0x2B, 0x02, 0x00, 0x8F, 0x01, 0x00];

        Assert.Equal((1200, 400), ImageSize.TryRead(PngHeader(1200, 400)));
        Assert.Equal((1600, 2000), ImageSize.TryRead(jpeg));
        Assert.Equal((556, 400), ImageSize.TryRead(webp));
        Assert.Null(ImageSize.TryRead([0x00, 0x00, 0x01, 0x00, 0x01, 0x00]));
    }

    /// <summary>PNG signature and IHDR chunk: enough for the type detection and the size, not a drawable image.</summary>
    private static byte[] PngHeader(int width, int height)
    {
        var bytes = new byte[33];
        new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, (byte)'I', (byte)'H', (byte)'D', (byte)'R' }.CopyTo(bytes, 0);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(16), width);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(20), height);
        bytes[24] = 8;
        bytes[25] = 6;
        return bytes;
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

    private Task<JsonNode> CallToolAsync(string host, string token, string name, JsonObject arguments)
        => McpTestClient.CallToolAsync(_factory, host, token, name, arguments);

    private Task<JsonNode> RpcAsync(string host, string token, string method, JsonObject? parameters)
        => McpTestClient.RpcAsync(_factory, host, token, method, parameters);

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
