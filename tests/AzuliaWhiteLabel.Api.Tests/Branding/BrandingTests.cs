using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using AzuliaWhiteLabel.Api.Access;
using AzuliaWhiteLabel.Api.Tests.Infrastructure;
using AzuliaWhiteLabel.Application.Tenants.Queries.GetCurrentTenant;

namespace AzuliaWhiteLabel.Api.Tests.Branding;

[Collection(PostgresCollection.Name)]
public sealed class BrandingTests(PostgresFixture postgres) : IAsyncLifetime
{
    private static readonly byte[] Png =
        Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");

    private ApiFactory _factory = null!;

    public Task InitializeAsync()
    {
        _factory = new ApiFactory(postgres);
        return Task.CompletedTask;
    }

    [Fact]
    public async Task Tenant_without_branding_gets_the_neutral_defaults()
    {
        var tenant = await TenantSeeder.CreateAsync(_factory.Services, "Escola Azul");

        var current = await GetTenantAsync(tenant.Hosts[0].Value);

        Assert.Equal("Escola Azul", current.Branding.ProductName);
        Assert.Null(current.Branding.Theme.Primary);
        Assert.Equal("Alunos e turmas", current.Branding.ModuleLabels["students"]);
        Assert.Equal("turma", current.Branding.Terms["classGroup"].Singular);
        Assert.Null(current.Branding.Assets.Logo);
    }

    [Fact]
    public async Task Changing_the_brand_of_one_tenant_changes_only_that_tenant()
    {
        var (host, admin) = await TenantWithAdminAsync("Rede Azul");
        var (otherHost, _) = await TenantWithAdminAsync("Rede Coral");

        var response = await _factory.ClientFor(host, admin).PutAsJsonAsync("/api/tenant/branding", new
        {
            productName = "Mergulho Pro",
            primaryColor = "#0B3D91",
            radius = "rounded",
            moduleLabels = new Dictionary<string, string> { ["students"] = "Tripulantes" },
            terms = new Dictionary<string, object>
            {
                ["classGroup"] = new { singular = "grupo", plural = "grupos", gender = "masculine" }
            }
        });
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        var mine = (await GetTenantAsync(host)).Branding;
        var other = (await GetTenantAsync(otherHost)).Branding;

        Assert.Equal(("Mergulho Pro", "#0b3d91", "#ffffff", "rounded"),
            (mine.ProductName, mine.Theme.Primary, mine.Theme.PrimaryForeground, mine.Theme.Radius));
        Assert.Equal("Tripulantes", mine.ModuleLabels["students"]);
        Assert.Equal("grupo", mine.Terms["classGroup"].Singular);
        Assert.Equal(("Rede Coral", null, "Alunos e turmas"), (other.ProductName, other.Theme.Primary, other.ModuleLabels["students"]));
    }

    [Fact]
    public async Task Low_contrast_primary_is_refused_with_a_message()
    {
        var (host, admin) = await TenantWithAdminAsync("Rede Azul");

        var response = await _factory.ClientFor(host, admin)
            .PutAsJsonAsync("/api/tenant/branding", new { primaryColor = "#ffe066" });

        await AssertCodeAsync(response, HttpStatusCode.BadRequest, "Branding.PrimaryContrastTooLow");
    }

    [Fact]
    public async Task Sidebar_colors_are_saved_and_the_text_is_derived_when_not_chosen()
    {
        var (host, admin) = await TenantWithAdminAsync("Rede Azul");
        var client = _factory.ClientFor(host, admin);

        var response = await client.PutAsJsonAsync("/api/tenant/branding", new { sidebarColor = "#0B3D91" });
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        var branding = (await GetTenantAsync(host)).Branding;
        Assert.Equal(("#0b3d91", "#ffffff", null), (branding.Theme.Sidebar, branding.Theme.SidebarForeground,
            branding.Overrides.SidebarForeground));

        await AssertCodeAsync(
            await client.PutAsJsonAsync("/api/tenant/branding", new { sidebarColor = "#0b3d91", sidebarForeground = "#1e3a8a" }),
            HttpStatusCode.BadRequest, "Branding.SidebarContrastTooLow");
    }

    [Fact]
    public async Task Error_messages_use_the_vocabulary_of_the_tenant()
    {
        var (host, admin) = await TenantWithAdminAsync("Rede Azul");
        var client = _factory.ClientFor(host, admin);
        await client.PutAsJsonAsync("/api/tenant/branding", new
        {
            terms = new Dictionary<string, object>
            {
                ["school"] = new { singular = "base", plural = "bases", gender = "feminine" }
            }
        });

        var response = await client.PostAsync($"/api/schools/{Guid.NewGuid()}/pause", null);

        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("Base não encontrada.", problem.RootElement.GetProperty("title").GetString());
    }

    [Fact]
    public async Task Uploaded_logo_is_served_anonymously_and_svg_is_refused()
    {
        var (host, admin) = await TenantWithAdminAsync("Rede Azul");
        var client = _factory.ClientFor(host, admin);

        Assert.Equal(HttpStatusCode.NoContent, (await UploadAsync(client, "logo", Png, "logo.png")).StatusCode);
        await AssertCodeAsync(await UploadAsync(client, "logo", "<svg onload='x'/>"u8.ToArray(), "logo.svg"),
            HttpStatusCode.BadRequest, "Branding.AssetTypeNotAllowed");

        var logoUrl = (await GetTenantAsync(host)).Branding.Assets.Logo;
        Assert.NotNull(logoUrl);

        var logo = await _factory.ClientFor(host).GetAsync(logoUrl);
        Assert.Equal(HttpStatusCode.OK, logo.StatusCode);
        Assert.Equal("image/png", logo.Content.Headers.ContentType?.MediaType);
        Assert.Equal(Png, await logo.Content.ReadAsByteArrayAsync());

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync("/api/tenant/branding/assets/logo")).StatusCode);
        Assert.Null((await GetTenantAsync(host)).Branding.Assets.Logo);
    }

    [Fact]
    public async Task Only_admins_edit_the_brand()
    {
        var tenant = await TenantSeeder.CreateAsync(_factory.Services, "Rede Azul");
        var school = await AccessSeeder.CreateSchoolAsync(_factory.Services, tenant.Id);
        var manager = Guid.NewGuid();
        await AccessSeeder.AddToSchoolAsync(_factory.Services, tenant.Id, manager, school.Id, Domain.Access.SchoolRole.Manager);

        var response = await _factory.ClientFor(tenant.Hosts[0].Value, manager)
            .PutAsJsonAsync("/api/tenant/branding", new { productName = "X" });

        await AssertCodeAsync(response, HttpStatusCode.Forbidden, "Access.TenantAdminRequired");
    }

    [Fact]
    public async Task Platform_operator_tenant_keeps_the_default_theme()
    {
        var tenant = await TenantSeeder.CreateAsync(
            _factory.Services, "Operação da plataforma", slug: Domain.Tenants.Tenant.PlatformOperatorSlug);
        var admin = Guid.NewGuid();
        await AccessSeeder.MakeTenantAdminAsync(_factory.Services, tenant.Id, admin);
        var client = _factory.ClientFor(tenant.Hosts[0].Value, admin);

        await AssertCodeAsync(await client.PutAsJsonAsync("/api/tenant/branding", new { primaryColor = "#0B3D91" }),
            HttpStatusCode.Forbidden, "Branding.PlatformBrandLocked");
        await AssertCodeAsync(await UploadAsync(client, "logo", Png, "logo.png"),
            HttpStatusCode.Forbidden, "Branding.PlatformBrandLocked");
        await AssertCodeAsync(await client.DeleteAsync("/api/tenant/branding/assets/logo"),
            HttpStatusCode.Forbidden, "Branding.PlatformBrandLocked");
    }

    private async Task<(string Host, Guid Admin)> TenantWithAdminAsync(string name)
    {
        var tenant = await TenantSeeder.CreateAsync(_factory.Services, name);
        var admin = Guid.NewGuid();
        await AccessSeeder.MakeTenantAdminAsync(_factory.Services, tenant.Id, admin);
        return (tenant.Hosts[0].Value, admin);
    }

    private async Task<CurrentTenantDto> GetTenantAsync(string host)
        => (await _factory.ClientFor(host).GetFromJsonAsync<CurrentTenantDto>("/api/tenant"))!;

    private static Task<HttpResponseMessage> UploadAsync(HttpClient client, string asset, byte[] bytes, string fileName)
    {
        var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        form.Add(file, "file", fileName);
        return client.PutAsync($"/api/tenant/branding/assets/{asset}", form);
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
