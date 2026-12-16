using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AzuliaWhiteLabel.Api.Access;
using AzuliaWhiteLabel.Api.Tests.Infrastructure;
using AzuliaWhiteLabel.Application.Integrations;
using AzuliaWhiteLabel.Domain.Access;
using AzuliaWhiteLabel.Domain.Common;
using AzuliaWhiteLabel.Domain.Integrations;
using Dapper;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace AzuliaWhiteLabel.Api.Tests.Integrations;

/// <summary>Central of integrations (120) and the reconciliation engine (121), with a fake EVO connector.</summary>
[Collection(PostgresCollection.Name)]
public sealed class IntegrationTests(PostgresFixture postgres) : IAsyncLifetime
{
    private readonly FakeConnector _vendor = new();
    private ApiFactory _factory = null!;

    public Task InitializeAsync()
    {
        _factory = new ApiFactory(postgres) { TestServices = s => s.AddSingleton<IVendorConnector>(_vendor) };
        return Task.CompletedTask;
    }

    [Fact]
    public async Task Credential_is_write_only_and_reconciliation_goes_through_preview_and_locks()
    {
        var (client, schoolId, teacher) = await SchoolAsync();

        // Catalog: the four vendors have connectors (EVO is the fake here).
        var vendors = await client.GetFromJsonAsync<JsonElement>("/api/school/integration/vendors");
        Assert.Equal(["pacto", "evo", "tecnofit", "nextFit"], vendors.EnumerateArray().Select(v => v.GetProperty("code").GetString()));
        Assert.All(vendors.EnumerateArray(), v => Assert.True(v.GetProperty("connectorAvailable").GetBoolean()));

        // Next Fit's address is editable, but only within nextfit.com.br: the key never goes anywhere else.
        await OkAsync(client.PutAsJsonAsync("/api/school/integration/vendor", new { vendor = "nextFit" }));
        await CodeAsync(client.PutAsJsonAsync("/api/school/integration/credential",
            new { fields = new { apiKey = "k", baseUrl = "https://api.nextfit.com.br.evil.com" } }), HttpStatusCode.BadRequest,
            "Integration.HostNotAllowed");
        await OkAsync(client.PutAsJsonAsync("/api/school/integration/credential",
            new { fields = new { apiKey = "k", baseUrl = "https://API.nextfit.com.br/" } }));
        Assert.Equal("https://api.nextfit.com.br", (await client.GetFromJsonAsync<JsonElement>("/api/school/integration"))
            .GetProperty("publicFields").GetProperty("baseUrl").GetString());

        await OkAsync(client.PutAsJsonAsync("/api/school/integration/vendor", new { vendor = "evo" }));
        await CodeAsync(client.PutAsJsonAsync("/api/school/integration/credential", new { fields = new { dns = "escola" } }),
            HttpStatusCode.BadRequest, "Integration.CredentialFieldMissing");
        await OkAsync(client.PutAsJsonAsync("/api/school/integration/credential", new { fields = new { dns = "escola", secretKey = "s3cr3t-key" } }));
        // Correcting only the public field keeps the secret.
        await OkAsync(client.PutAsJsonAsync("/api/school/integration/credential", new { fields = new { dns = "escola2", secretKey = "" } }));

        var state = await client.GetStringAsync("/api/school/integration");
        Assert.DoesNotContain("s3cr3t-key", state);
        Assert.Contains("escola2", state);
        // Decrypted only on the way to the connector.
        await OkAsync(client.PostAsync("/api/school/integration/test", null));
        Assert.Equal(("escola2", "s3cr3t-key"), (_vendor.LastCredential?["dns"], _vendor.LastCredential?["secretKey"]));
        await using (var db = new NpgsqlConnection(postgres.ConnectionString))
            Assert.DoesNotContain("s3cr3t-key", System.Text.Encoding.UTF8.GetString(
                await db.QuerySingleAsync<byte[]>("select credential from school_integrations where school_id = @schoolId", new { schoolId })));

        // Nothing runs before the school says which modalities are swimming.
        await CodeAsync(client.PostAsJsonAsync("/api/school/integration/runs", new { apply = false }), HttpStatusCode.UnprocessableEntity,
            "Integration.CategoriesRequired");
        var categories = await client.GetFromJsonAsync<JsonElement>("/api/school/integration/categories");
        Assert.Equal("natacao", categories[0].GetProperty("code").GetString());
        await OkAsync(client.PutAsJsonAsync("/api/school/integration/settings",
            new { reconciliationEnabled = false, maxAge = (int?)null, deactivationLimitPct = 10, categories = new[] { "natacao" } }));

        // Preview writes nothing but the log.
        _vendor.Students = [Person("101"), Person("102"), Person("103", active: false), Person("104")];
        var preview = await RunAsync(client, apply: false);
        Assert.Equal(("previewed", 3), (preview.GetProperty("status").GetString(), preview.GetProperty("create").GetArrayLength()));
        Assert.Equal(0, await CountAsync("select count(*) from students where school_id = @schoolId", schoolId));

        var applied = await RunAsync(client, apply: true);
        Assert.Equal("applied", applied.GetProperty("status").GetString());
        Assert.Equal(3, await CountAsync("""
            select count(*) from students s
            join enrollments e on e.student_id = s.id and e.status = 'active'
            join class_groups g on g.id = e.class_group_id and g.holding_kind = 'pending_distribution'
            join integration_student_links l on l.student_id = s.id and l.vendor = 'evo'
            where s.school_id = @schoolId and s.guardian_name = 'Responsável não informado'
            """, schoolId));

        // Running again changes nothing.
        Assert.Equal(0, (await RunAsync(client, apply: true)).GetProperty("create").GetArrayLength());

        // Lock A: a vendor failure is a failed run, never "everybody left"; and neither is an empty list.
        _vendor.Fail = true;
        var failed = await RunAsync(client, apply: true);
        Assert.Equal(("failed", "Integration.VendorRateLimited"),
            (failed.GetProperty("status").GetString(), failed.GetProperty("errorCode").GetString()));
        Assert.Equal(3, await CountAsync("select count(*) from students where school_id = @schoolId and is_active", schoolId));
        _vendor.Fail = false;
        var students = _vendor.Students;
        _vendor.Students = [];
        Assert.Equal("Integration.EmptyScope", (await RunAsync(client, apply: true)).GetProperty("errorCode").GetString());
        Assert.Equal(3, await CountAsync("select count(*) from students where school_id = @schoolId and is_active", schoolId));
        _vendor.Students = students;
        var logged = (await client.GetFromJsonAsync<JsonElement>("/api/school/integration")).GetProperty("runs");
        Assert.Equal("Integration.EmptyScope", logged[0].GetProperty("message").GetString());

        // Lock B: 2 of 3 leaving is above the 10% limit: blocked and paused, nothing applied.
        _vendor.Students = [Person("101")];
        Assert.Equal("blocked", (await RunAsync(client, apply: true)).GetProperty("status").GetString());
        Assert.Equal(3, await CountAsync("select count(*) from students where school_id = @schoolId and is_active", schoolId));
        await CodeAsync(client.PostAsJsonAsync("/api/school/integration/runs", new { apply = true }), HttpStatusCode.UnprocessableEntity,
            "Integration.Paused");
        var paused = await client.GetFromJsonAsync<JsonElement>("/api/school/integration");
        Assert.Equal(("paused", "deactivationLimit"), (paused.GetProperty("status").GetString(), paused.GetProperty("pausedReason").GetString()));

        // One run at a time per school.
        _vendor.Delay = TimeSpan.FromSeconds(2);
        var running = await client.PostAsJsonAsync("/api/school/integration/runs", new { apply = false });
        await CodeAsync(client.PostAsJsonAsync("/api/school/integration/runs", new { apply = false }), HttpStatusCode.Conflict,
            "Integration.RunInProgress");
        await WaitAsync(client, (await running.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid());
        _vendor.Delay = TimeSpan.Zero;

        // Resuming means "I looked at it": the next run applies above the limit, once.
        await OkAsync(client.PostAsync("/api/school/integration/resume", null));
        Assert.Equal("applied", (await RunAsync(client, apply: true)).GetProperty("status").GetString());
        Assert.Equal(1, await CountAsync("select count(*) from students where school_id = @schoolId and is_active", schoolId));

        // With students linked, switching vendor is blocked; teachers do not manage integrations.
        await CodeAsync(client.PutAsJsonAsync("/api/school/integration/vendor", new { vendor = "tecnofit" }),
            HttpStatusCode.UnprocessableEntity, "Integration.VendorChangeBlocked");
        Assert.Equal(HttpStatusCode.Forbidden, (await teacher.GetAsync("/api/school/integration")).StatusCode);
    }

    [Fact]
    public async Task Daily_job_runs_only_schools_with_reconciliation_on_each_in_its_own_tenant()
    {
        var (client, schoolId, _) = await SchoolAsync();
        var (other, otherSchoolId, _) = await SchoolAsync();
        foreach (var c in new[] { client, other })
        {
            await OkAsync(c.PutAsJsonAsync("/api/school/integration/vendor", new { vendor = "evo" }));
            await OkAsync(c.PutAsJsonAsync("/api/school/integration/credential", new { fields = new { dns = "x", secretKey = "y" } }));
        }
        await OkAsync(client.PutAsJsonAsync("/api/school/integration/settings",
            new { reconciliationEnabled = true, maxAge = (int?)null, deactivationLimitPct = 10, categories = new[] { "natacao" } }));
        _vendor.Students = [Person("201"), Person("202")];

        await _factory.Services.GetRequiredService<AzuliaWhiteLabel.Infrastructure.Jobs.IJobTrigger>()
            .RunNowAsync("integration-reconciliation", CancellationToken.None);

        Assert.Equal(2, await CountAsync("select count(*) from students where school_id = @schoolId", schoolId));
        Assert.Equal(0, await CountAsync("select count(*) from students where school_id = @schoolId", otherSchoolId));
        Assert.Equal(["natacao"], _vendor.LastRequest?.Categories);
        var runs = (await client.GetFromJsonAsync<JsonElement>("/api/school/integration")).GetProperty("runs");
        Assert.Equal(("scheduled", "applied"), (runs[0].GetProperty("trigger").GetString(), runs[0].GetProperty("status").GetString()));
    }

    private async Task<(HttpClient Manager, Guid SchoolId, HttpClient Teacher)> SchoolAsync()
    {
        var tenant = await TenantSeeder.CreateAsync(_factory.Services, "Rede Azul");
        var school = await AccessSeeder.CreateSchoolAsync(_factory.Services, tenant.Id);
        var (manager, teacher) = (Guid.NewGuid(), Guid.NewGuid());
        await AccessSeeder.AddToSchoolAsync(_factory.Services, tenant.Id, manager, school.Id, SchoolRole.Manager);
        await AccessSeeder.AddToSchoolAsync(_factory.Services, tenant.Id, teacher, school.Id, SchoolRole.Teacher);
        HttpClient For(Guid user)
        {
            var c = _factory.ClientFor(tenant.Hosts[0].Value, user);
            c.DefaultRequestHeaders.Add(AccessPolicyExtensions.SchoolHeader, school.Id.ToString());
            return c;
        }
        return (For(manager), school.Id, For(teacher));
    }

    private static VendorStudent Person(string id, bool active = true)
        => new(id, $"Aluno {id}", new DateOnly(2015, 5, 1), active, null, "11999998888", "familia@exemplo.com", "female", null);

    /// <summary>Starts a run and follows it to the end, as the screen does.</summary>
    private static async Task<JsonElement> RunAsync(HttpClient client, bool apply)
    {
        var response = await client.PostAsJsonAsync("/api/school/integration/runs", new { apply });
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        var state = await WaitAsync(client, (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid());
        return state.GetProperty("result");
    }

    private static async Task<JsonElement> WaitAsync(HttpClient client, Guid runId)
    {
        for (var i = 0; i < 300; i++)
        {
            var state = await client.GetFromJsonAsync<JsonElement>($"/api/school/integration/runs/{runId}");
            if (state.GetProperty("status").GetString() != "running") return state;
            await Task.Delay(50);
        }
        throw new TimeoutException("The integration run did not finish.");
    }

    private async Task<int> CountAsync(string sql, Guid schoolId)
    {
        await using var db = new NpgsqlConnection(postgres.ConnectionString);
        return await db.ExecuteScalarAsync<int>(sql, new { schoolId });
    }

    private static async Task OkAsync(Task<HttpResponseMessage> request)
    {
        var response = await request;
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
    }

    private static async Task CodeAsync(Task<HttpResponseMessage> request, HttpStatusCode status, string code)
    {
        var response = await request;
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(status == response.StatusCode, $"{response.StatusCode}: {body}");
        using var problem = JsonDocument.Parse(body);
        Assert.Equal(code, problem.RootElement.GetProperty("code").GetString());
    }

    public async Task DisposeAsync() => await _factory.DisposeAsync();

    private sealed class FakeConnector : IVendorConnector
    {
        public IReadOnlyList<VendorStudent> Students { get; set; } = [];
        public bool Fail { get; set; }
        public TimeSpan Delay { get; set; }
        public VendorCredential? LastCredential { get; private set; }
        public VendorListRequest? LastRequest { get; private set; }

        public IntegrationVendor Vendor => IntegrationVendor.Evo;

        public Task<Result<VendorAccountInfo>> TestAsync(VendorCredential credential, CancellationToken ct)
        {
            LastCredential = credential;
            return Task.FromResult(Result.Success(new VendorAccountInfo(Students.Count, false, null)));
        }

        public Task<Result<IReadOnlyList<VendorCategory>>> ListCategoriesAsync(VendorCredential credential, CancellationToken ct)
            => Task.FromResult(Result.Success<IReadOnlyList<VendorCategory>>([new VendorCategory("natacao", "Natação", false)]));

        public async Task<Result<IReadOnlyList<VendorStudent>>> ListStudentsAsync(VendorCredential credential, VendorListRequest request,
            CancellationToken ct)
        {
            LastCredential = credential;
            LastRequest = request;
            await Task.Delay(Delay, ct);
            return Fail
                ? Result.Failure<IReadOnlyList<VendorStudent>>(IntegrationErrors.VendorRateLimited)
                : Result.Success(Students);
        }
    }
}
