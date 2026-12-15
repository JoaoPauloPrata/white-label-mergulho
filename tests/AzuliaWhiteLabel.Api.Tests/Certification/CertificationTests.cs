using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AzuliaWhiteLabel.Api.Access;
using AzuliaWhiteLabel.Api.Tests.Infrastructure;
using AzuliaWhiteLabel.Domain.Access;
using Dapper;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace AzuliaWhiteLabel.Api.Tests.Certification;

/// <summary>Certification track (082-084): answers stay on the server, modules are sequential, one certificate per member.</summary>
[Collection(PostgresCollection.Name)]
public sealed class CertificationTests(PostgresFixture postgres) : IAsyncLifetime
{
    private ApiFactory _factory = null!;

    public Task InitializeAsync()
    {
        _factory = new ApiFactory(postgres);
        return Task.CompletedTask;
    }

    [Fact]
    public async Task Track_is_sequential_graded_on_the_server_and_issues_one_certificate()
    {
        var tenant = await TenantSeeder.CreateAsync(_factory.Services, "Rede Azul");
        var school = await AccessSeeder.CreateSchoolAsync(_factory.Services, tenant.Id);
        var (admin, teacher) = (Guid.NewGuid(), Guid.NewGuid());
        await AccessSeeder.MakeTenantAdminAsync(_factory.Services, tenant.Id, admin);
        await AccessSeeder.AddToSchoolAsync(_factory.Services, tenant.Id, teacher, school.Id, SchoolRole.Teacher);
        HttpClient C(Guid u)
        {
            var c = _factory.ClientFor(tenant.Hosts[0].Value, u);
            c.DefaultRequestHeaders.Add(AccessPolicyExtensions.SchoolHeader, school.Id.ToString());
            return c;
        }

        object Module(string title) => new
        {
            title, workloadMinutes = 90, passPercent = 50, isPublished = true,
            lessons = new[] { new { title = "Aula", kind = "video", url = "https://example.com/v" } },
            quiz = new[] { new { prompt = "2+2?", options = new[] { "3", "4" }, answer = 1 }, new { prompt = "Céu?", options = new[] { "azul", "verde" }, answer = 0 } }
        };
        var first = await IdAsync(await C(admin).PostAsJsonAsync("/api/certification/modules", Module("Módulo 1")));
        var second = await IdAsync(await C(admin).PostAsJsonAsync("/api/certification/modules", Module("Módulo 2")));
        Assert.Equal(HttpStatusCode.Forbidden, (await C(teacher).PostAsJsonAsync("/api/certification/modules", Module("x"))).StatusCode);

        var raw = await C(teacher).GetStringAsync("/api/certification/me");
        Assert.DoesNotContain("answer", raw, StringComparison.OrdinalIgnoreCase);

        // Locked module and incomplete track are refused.
        Assert.Equal(HttpStatusCode.Conflict, (await C(teacher).PostAsJsonAsync($"/api/certification/modules/{second}/attempts", new { answers = new[] { 1, 0 } })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await C(teacher).PostAsync("/api/certification/certificate", null)).StatusCode);

        var failed = await (await C(teacher).PostAsJsonAsync($"/api/certification/modules/{first}/attempts", new { answers = new[] { 0, 1 } })).Content.ReadFromJsonAsync<JsonElement>();
        Assert.False(failed.GetProperty("passed").GetBoolean());
        await C(teacher).PostAsJsonAsync($"/api/certification/modules/{first}/attempts", new { answers = new[] { 1, 0 } });
        await C(teacher).PostAsJsonAsync($"/api/certification/modules/{second}/attempts", new { answers = new[] { 1, 1 } });

        var track = await C(teacher).GetFromJsonAsync<JsonElement>("/api/certification/me");
        Assert.Equal(100, track.GetProperty("percent").GetInt32());
        Assert.Equal(180, track.GetProperty("workloadDoneMinutes").GetInt32());

        // Without CPF there is no certificate; with it, one certificate, downloaded again without reissuing.
        Assert.Equal(HttpStatusCode.Conflict, (await C(teacher).PostAsync("/api/certification/certificate", null)).StatusCode);
        await using (var db = new NpgsqlConnection(postgres.ConnectionString))
            await db.ExecuteAsync("""
                insert into profiles (user_id, full_name, cpf, created_at, updated_at) values (@Id, 'Ana Souza', '52998224725', now(), now())
                on conflict (user_id) do update set cpf = excluded.cpf;
                """, new { Id = teacher });
        var link = (await (await C(teacher).PostAsync("/api/certification/certificate", null)).Content.ReadFromJsonAsync<JsonElement>()).GetProperty("url").GetString()!;
        Assert.Equal("%PDF"u8.ToArray(), (await _factory.ClientFor(tenant.Hosts[0].Value).GetByteArrayAsync(link))[..4]);
        await C(teacher).PostAsync("/api/certification/certificate", null);
        await using (var db = new NpgsqlConnection(postgres.ConnectionString))
            Assert.Equal(1, await db.ExecuteScalarAsync<int>("select count(*) from certificates where user_id = @Id", new { Id = teacher }));
    }

    private static async Task<Guid> IdAsync(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    public async Task DisposeAsync() => await _factory.DisposeAsync();
}
