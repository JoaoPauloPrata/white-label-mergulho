using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using AzuliaWhiteLabel.Api.Access;
using AzuliaWhiteLabel.Api.Tests.Infrastructure;
using AzuliaWhiteLabel.Application.Wall;
using AzuliaWhiteLabel.Domain.Access;

namespace AzuliaWhiteLabel.Api.Tests.Wall;

/// <summary>Wall (091): private images by temporary link, school isolation, likes, comments, moderation.</summary>
[Collection(PostgresCollection.Name)]
public sealed class WallTests(PostgresFixture postgres) : IAsyncLifetime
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
    public async Task Post_image_opens_only_by_temporary_link_on_the_own_tenant_and_other_schools_do_not_see_the_wall()
    {
        var tenant = await TenantSeeder.CreateAsync(_factory.Services, "Rede Azul");
        var otherTenant = await TenantSeeder.CreateAsync(_factory.Services, "Rede Coral");
        var school = await AccessSeeder.CreateSchoolAsync(_factory.Services, tenant.Id);
        var otherSchool = await AccessSeeder.CreateSchoolAsync(_factory.Services, tenant.Id);
        var (coordinator, teacher, outsider) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        await AccessSeeder.AddToSchoolAsync(_factory.Services, tenant.Id, coordinator, school.Id, SchoolRole.Coordinator);
        await AccessSeeder.AddToSchoolAsync(_factory.Services, tenant.Id, teacher, school.Id, SchoolRole.Teacher);
        await AccessSeeder.AddToSchoolAsync(_factory.Services, tenant.Id, outsider, otherSchool.Id, SchoolRole.Manager);
        var host = tenant.Hosts[0].Value;
        HttpClient C(Guid u, Guid s)
        {
            var c = _factory.ClientFor(host, u);
            c.DefaultRequestHeaders.Add(AccessPolicyExtensions.SchoolHeader, s.ToString());
            return c;
        }

        var form = new MultipartFormDataContent { { new StringContent("Aula especial hoje!"), "content" } };
        var image = new ByteArrayContent(Png);
        image.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        form.Add(image, "image", "foto.png");
        Assert.Equal(HttpStatusCode.Created, (await C(coordinator, school.Id).PostAsync("/api/wall", form)).StatusCode);

        var feed = (await C(teacher, school.Id).GetFromJsonAsync<List<WallPostDto>>("/api/wall"))!;
        var post = Assert.Single(feed);
        Assert.False(post.CanEdit);
        Assert.StartsWith("/api/files/", post.ImageUrl);

        Assert.Equal(Png, await _factory.ClientFor(host).GetByteArrayAsync(post.ImageUrl));
        Assert.Equal(HttpStatusCode.NotFound, (await _factory.ClientFor(otherTenant.Hosts[0].Value).GetAsync(post.ImageUrl)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _factory.ClientFor(host).GetAsync(post.ImageUrl + "x")).StatusCode);

        Assert.Empty((await C(outsider, otherSchool.Id).GetFromJsonAsync<List<WallPostDto>>("/api/wall"))!);
        Assert.Equal(HttpStatusCode.Forbidden, (await C(outsider, school.Id).GetAsync("/api/wall")).StatusCode);

        await C(teacher, school.Id).PostAsync($"/api/wall/{post.Id}/like", null);
        await C(teacher, school.Id).PostAsJsonAsync($"/api/wall/{post.Id}/comments", new { content = "Que legal!" });
        Assert.Equal(HttpStatusCode.Forbidden, (await C(teacher, school.Id).DeleteAsync($"/api/wall/{post.Id}")).StatusCode);

        feed = (await C(coordinator, school.Id).GetFromJsonAsync<List<WallPostDto>>("/api/wall"))!;
        Assert.Equal((1, "Que legal!", true), (feed[0].Likes, feed[0].Comments.Single().Content, feed[0].CanEdit));
        Assert.Equal(HttpStatusCode.NoContent, (await C(coordinator, school.Id).DeleteAsync($"/api/wall/{post.Id}")).StatusCode);
    }

    public async Task DisposeAsync() => await _factory.DisposeAsync();
}
