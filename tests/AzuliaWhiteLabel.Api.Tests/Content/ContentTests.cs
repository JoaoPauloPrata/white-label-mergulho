using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AzuliaWhiteLabel.Api.Access;
using AzuliaWhiteLabel.Api.Tests.Infrastructure;
using AzuliaWhiteLabel.Application.Content;
using AzuliaWhiteLabel.Domain.Access;

namespace AzuliaWhiteLabel.Api.Tests.Content;

/// <summary>Library (080/081).</summary>
[Collection(PostgresCollection.Name)]
public sealed class ContentTests(PostgresFixture postgres) : IAsyncLifetime
{
    private static readonly byte[] Pdf = "%PDF-1.4\n%%EOF"u8.ToArray();

    private ApiFactory _factory = null!;

    public Task InitializeAsync()
    {
        _factory = new ApiFactory(postgres);
        return Task.CompletedTask;
    }

    [Fact]
    public async Task Drafts_stay_hidden_and_published_pdfs_open_by_temporary_link()
    {
        var tenant = await TenantSeeder.CreateAsync(_factory.Services, "Rede Azul");
        var school = await AccessSeeder.CreateSchoolAsync(_factory.Services, tenant.Id);
        var (admin, teacher) = (Guid.NewGuid(), Guid.NewGuid());
        await AccessSeeder.MakeTenantAdminAsync(_factory.Services, tenant.Id, admin);
        await AccessSeeder.AddToSchoolAsync(_factory.Services, tenant.Id, teacher, school.Id, SchoolRole.Teacher);
        var host = tenant.Hosts[0].Value;
        HttpClient C(Guid u, Guid s)
        {
            var c = _factory.ClientFor(host, u);
            c.DefaultRequestHeaders.Add(AccessPolicyExtensions.SchoolHeader, s.ToString());
            return c;
        }

        var folder = await IdAsync(await C(admin, school.Id).PostAsJsonAsync("/api/content/library/folders",
            new { title = "Plano de aula 1", isPublished = false }));
        var form = new MultipartFormDataContent
        {
            { new StringContent("Plano em PDF"), "title" }, { new StringContent("pdf"), "kind" },
            { new ByteArrayContent(Pdf), "file", "plano.pdf" }
        };
        var item = await IdAsync(await C(admin, school.Id).PostAsync($"/api/content/library/folders/{folder}/items", form));

        Assert.Empty((await C(teacher, school.Id).GetFromJsonAsync<List<ContentFolderDto>>("/api/content/library"))!);
        Assert.Equal(HttpStatusCode.NotFound, (await C(teacher, school.Id).GetAsync($"/api/content/library/items/{item}/link")).StatusCode);

        await C(admin, school.Id).PutAsJsonAsync($"/api/content/library/folders/{folder}", new { title = "Plano de aula 1", isPublished = true });
        var visible = (await C(teacher, school.Id).GetFromJsonAsync<List<ContentFolderDto>>("/api/content/library?search=plano"))!;
        Assert.Equal("Plano em PDF", visible.Single().Items.Single().Title);

        var link = (await C(teacher, school.Id).GetFromJsonAsync<JsonElement>($"/api/content/library/items/{item}/link")).GetProperty("url").GetString()!;
        Assert.Equal(Pdf, await _factory.ClientFor(host).GetByteArrayAsync(link));

        // The family content section no longer exists: the unmapped route is refused like any other.
        Assert.False((await C(admin, school.Id).GetAsync("/api/content/family")).IsSuccessStatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await C(teacher, school.Id).PostAsJsonAsync("/api/content/library/folders", new { title = "x", isPublished = true })).StatusCode);
    }

    private static async Task<Guid> IdAsync(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    public async Task DisposeAsync() => await _factory.DisposeAsync();
}
