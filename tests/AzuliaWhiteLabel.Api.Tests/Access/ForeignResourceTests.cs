using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using AzuliaWhiteLabel.Api.Access;
using AzuliaWhiteLabel.Api.Tests.Infrastructure;
using AzuliaWhiteLabel.Application.Students;
using AzuliaWhiteLabel.Domain.Access;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using Microsoft.Extensions.DependencyInjection;

namespace AzuliaWhiteLabel.Api.Tests.Access;

/// <summary>
/// Resource isolation (task 130): the school of the header is allowed, but the ids in the route belong to another
/// school of the same tenant or to another tenant. Every endpoint with an id in the route is called with every seeded
/// foreign id and a body that satisfies most validators; no write may succeed and no response may carry foreign data.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class ForeignResourceTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const string ClassName = "Turma Secreta";
    private const string StudentName = "Aluno Secreto";
    private const string NoteText = "Nota secreta";
    private const string PostText = "Post secreto";
    private const string CategoryName = "Categoria secreta";

    // Deletes that answer 204 for an id they do not find (idempotent); the integrity check proves nothing was removed.
    private static readonly string[] IdempotentDeletes = ["/api/content/{section}/categories/{id:guid}"];

    private ApiFactory _factory = null!;

    public Task InitializeAsync()
    {
        _factory = new ApiFactory(postgres);
        return Task.CompletedTask;
    }

    [Fact]
    public async Task Ids_of_another_school_of_the_same_tenant_are_not_reachable()
    {
        var world = await SeedAsync();

        // Same user, manager of both schools, working on school B with the ids of school A.
        var failures = await SweepAsync(world, world.Host, world.Manager, world.SchoolB,
            policy => policy is SchoolPolicy);

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
        await AssertIntactAsync(world);
    }

    [Fact]
    public async Task Ids_of_another_tenant_are_not_reachable()
    {
        var world = await SeedAsync();

        var other = await TenantSeeder.CreateAsync(_factory.Services, "Rede Coral");
        var otherSchool = await AccessSeeder.CreateSchoolAsync(_factory.Services, other.Id);
        var intruder = Guid.NewGuid();
        await AccessSeeder.MakeTenantAdminAsync(_factory.Services, other.Id, intruder);
        await AccessSeeder.AddToSchoolAsync(_factory.Services, other.Id, intruder, otherSchool.Id, SchoolRole.Manager);

        var failures = await SweepAsync(world, other.Hosts[0].Value, intruder, otherSchool.Id,
            policy => policy is SchoolPolicy or TenantAdminPolicy or MemberPolicy);

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
        await AssertIntactAsync(world);
    }

    private sealed record World(
        string Host, Guid Admin, Guid Manager, Guid SchoolA, Guid SchoolB, Guid Level, Guid ClassId, Guid StudentId,
        Guid EnrollmentId, Guid NoteId, Guid PostId, Guid PeriodId, Guid CategoryId)
    {
        public Guid[] Ids => [Level, ClassId, StudentId, EnrollmentId, NoteId, PostId, PeriodId, CategoryId];
    }

    private async Task<World> SeedAsync()
    {
        var tenant = await TenantSeeder.CreateAsync(_factory.Services, "Rede Azul");
        var schoolA = await AccessSeeder.CreateSchoolAsync(_factory.Services, tenant.Id);
        var schoolB = await AccessSeeder.CreateSchoolAsync(_factory.Services, tenant.Id);
        var (admin, manager) = (Guid.NewGuid(), Guid.NewGuid());
        await AccessSeeder.MakeTenantAdminAsync(_factory.Services, tenant.Id, admin);
        await AccessSeeder.AddToSchoolAsync(_factory.Services, tenant.Id, manager, schoolA.Id, SchoolRole.Manager, seesAllClasses: true);
        await AccessSeeder.AddToSchoolAsync(_factory.Services, tenant.Id, manager, schoolB.Id, SchoolRole.Manager, seesAllClasses: true);
        var host = tenant.Hosts[0].Value;
        var a = Client(host, manager, schoolA.Id);

        var level = await IdOfAsync(await Client(host, admin, schoolA.Id).PostAsJsonAsync("/api/levels",
            new { name = $"Nível {Guid.NewGuid():N}", isActive = true, competencies = new[] { new { name = "Flutuar" } } }));
        var classId = await IdOfAsync(await a.PostAsJsonAsync("/api/classes", new
        {
            name = ClassName, capacity = 10, schedules = new[] { new { weekday = 1, start = "08:00:00", end = "09:00:00" } },
            coordinatorIds = Array.Empty<Guid>()
        }));
        var studentId = await IdOfAsync(await a.PostAsJsonAsync("/api/students", new
        {
            student = new { fullName = StudentName, guardianName = "Responsável", birthDate = "2015-04-02", levelId = level },
            classGroupId = classId
        }));
        var enrollmentId = (await a.GetFromJsonAsync<StudentProfileDto>($"/api/students/{studentId}"))!.Enrollments[0].Id;
        var noteId = await IdOfAsync(await a.PostAsJsonAsync($"/api/students/{studentId}/notes", new { body = NoteText }));
        var postId = await IdOfAsync(await a.PostAsync("/api/wall",
            new MultipartFormDataContent { { new StringContent(PostText), "content" } }));
        var periodId = await IdOfAsync(await a.PostAsJsonAsync("/api/school/evaluation-periods",
            new { name = "Período secreto", startDate = "2026-01-01", endDate = "2026-12-31" }));

        var categoryId = await IdOfAsync(await Client(host, admin, schoolA.Id).PostAsJsonAsync(
            "/api/content/library/categories", new { name = CategoryName }));

        return new World(host, admin, manager, schoolA.Id, schoolB.Id, level, classId, studentId, enrollmentId, noteId,
            postId, periodId, categoryId);
    }

    private async Task<List<string>> SweepAsync(
        World world, string host, Guid userId, Guid schoolId, Func<AccessPolicy, bool> include)
    {
        var markers = world.Ids.Select(id => id.ToString())
            .Concat([ClassName, StudentName, NoteText, PostText, CategoryName]).ToArray();
        var client = Client(host, userId, schoolId);
        var failures = new List<string>();

        var endpoints = _factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(e => e.RoutePattern.RawText?.StartsWith("/api", StringComparison.Ordinal) == true)
            .Where(e => e.Metadata.GetMetadata<AccessPolicy>() is { } policy && include(policy))
            .Where(e => e.RoutePattern.Parameters.Any(p => p.ParameterPolicies.Any(pp => pp.Content == "guid")))
            .ToList();
        Assert.NotEmpty(endpoints);

        foreach (var endpoint in endpoints)
        foreach (var id in world.Ids)
        {
            var method = endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods[0] ?? "GET";
            using var request = new HttpRequestMessage(new HttpMethod(method), PathWith(endpoint, id));
            if (method is not "GET" and not "DELETE")
                request.Content = new StringContent(PlausibleBody(world), Encoding.UTF8, "application/json");

            var response = await client.SendAsync(request);
            var body = await response.Content.ReadAsStringAsync();
            var leaked = markers.FirstOrDefault(m => body.Contains(m, StringComparison.OrdinalIgnoreCase));

            var idempotent = method == "DELETE" && response.StatusCode == System.Net.HttpStatusCode.NoContent
                && IdempotentDeletes.Contains(RawPattern(endpoint));
            if (response.IsSuccessStatusCode && method != "GET" && !idempotent)
                failures.Add($"{method} {request.RequestUri} succeeded ({(int)response.StatusCode})");
            else if (leaked is not null)
                failures.Add($"{method} {request.RequestUri} returned foreign data ({leaked})");
        }

        return failures;
    }

    /// <summary>Foreign data is still there and unchanged, seen from its own school.</summary>
    private async Task AssertIntactAsync(World world)
    {
        var a = Client(world.Host, world.Manager, world.SchoolA);

        var student = (await a.GetFromJsonAsync<StudentProfileDto>($"/api/students/{world.StudentId}"))!;
        Assert.Equal(StudentName, student.FullName);
        Assert.True(student.IsActive);
        Assert.Contains(student.Enrollments, e => e.Id == world.EnrollmentId && e.IsActive && e.ClassName == ClassName);

        var notes = await a.GetStringAsync($"/api/students/{world.StudentId}/notes");
        Assert.Contains(NoteText, notes);
        Assert.DoesNotContain("Invasão", notes);

        var wall = await a.GetStringAsync("/api/wall");
        Assert.Contains(PostText, wall);
        Assert.DoesNotContain("Invasão", wall);

        var classes = await a.GetStringAsync("/api/classes");
        Assert.Contains(ClassName, classes);
        Assert.DoesNotContain("Invasão", classes);

        Assert.Contains(CategoryName, await a.GetStringAsync("/api/content/library/categories"));
    }

    // Route pattern with the content section placeholder put back (sections are mapped as literals).
    private static string RawPattern(RouteEndpoint endpoint)
    {
        var raw = endpoint.RoutePattern.RawText ?? string.Empty;
        foreach (var section in new[] { "library", "tools", "updates" })
            raw = raw.Replace($"/content/{section}/", "/content/{section}/", StringComparison.Ordinal);
        return raw;
    }

    // Every guid route value gets the same foreign id; other values (e.g. a section) keep their literal.
    private static string PathWith(RouteEndpoint endpoint, Guid id) => "/" + string.Join('/',
        endpoint.RoutePattern.PathSegments.Select(segment => string.Concat(segment.Parts.Select(part => part switch
        {
            RoutePatternLiteralPart literal => literal.Content,
            RoutePatternParameterPart => id.ToString(),
            _ => string.Empty
        }))));

    // One JSON that binds to most request bodies (unknown properties are ignored), so a request is refused for the
    // foreign id, not for a missing field. Text fields say "Invasão" so a write that slips through is visible.
    private static string PlausibleBody(World world) => JsonSerializer.Serialize(new
    {
        name = "Invasão", content = "Invasão", body = "Invasão", reason = "Invasão", notes = "Invasão",
        fullName = "Invasão", guardianName = "Invasão", birthDate = "2015-04-02",
        student = new { fullName = "Invasão", guardianName = "Invasão" },
        classGroupId = world.ClassId, fromClassGroupId = world.ClassId, toClassGroupId = world.ClassId,
        levelId = world.Level, capacity = 10, isActive = true, promote = true, date = "2027-01-01",
        competencies = new[] { new { name = "Invasão" } }, schedules = Array.Empty<object>(), coordinatorIds = Array.Empty<Guid>()
    });

    private HttpClient Client(string host, Guid userId, Guid schoolId)
    {
        var client = _factory.ClientFor(host, userId);
        client.DefaultRequestHeaders.Add(AccessPolicyExtensions.SchoolHeader, schoolId.ToString());
        return client;
    }

    private static async Task<Guid> IdOfAsync(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    public async Task DisposeAsync() => await _factory.DisposeAsync();
}
