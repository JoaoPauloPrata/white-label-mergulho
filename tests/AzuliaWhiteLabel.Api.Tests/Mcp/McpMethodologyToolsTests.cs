using System.Text.Json.Nodes;
using AzuliaWhiteLabel.Api.Tests.Infrastructure;
using AzuliaWhiteLabel.Domain.Access;
using static AzuliaWhiteLabel.Api.Tests.Mcp.McpTestClient;

namespace AzuliaWhiteLabel.Api.Tests.Mcp;

/// <summary>Methodology tools of the MCP (task 075): levels with competencies and the evaluation scales.</summary>
[Collection(PostgresCollection.Name)]
public sealed class McpMethodologyToolsTests(PostgresFixture postgres) : IAsyncLifetime
{
    private ApiFactory _factory = null!;

    public Task InitializeAsync()
    {
        _factory = new ApiFactory(postgres);
        return Task.CompletedTask;
    }

    [Fact]
    public async Task Admin_sets_a_scale_keeping_the_rest_of_the_model()
    {
        var (host, admin, _) = await WorldAsync();
        var (_, token) = await CreateTokenAsync(_factory.ClientFor(host, admin));
        Task<JsonNode> Call(string tool, JsonObject args) => CallToolAsync(_factory, host, token, tool, args);

        var before = Json(await Call("get_methodology", new JsonObject()))["evaluationModel"]!;

        Assert.True((await Call("set_evaluation_scale", new JsonObject
        {
            ["scale"] = "competencies",
            ["grades"] = new JsonArray(
                new JsonObject { ["label"] = "Ainda não", ["points"] = 0, ["description"] = "Não realiza sem ajuda." },
                new JsonObject { ["label"] = "Domina", ["points"] = 1 })
        }))["isError"]?.GetValue<bool>() != true);
        Assert.True((await Call("set_evaluation_scale", new JsonObject
        {
            ["scale"] = "attitudes", ["numericFrom"] = 0, ["numericTo"] = 10
        }))["isError"]?.GetValue<bool>() != true);

        var model = Json(await Call("get_methodology", new JsonObject()))["evaluationModel"]!;
        var competencies = model["competencyGrades"]!.AsArray();
        Assert.Equal(["Ainda não", "Domina"], competencies.Select(g => g!["label"]!.GetValue<string>()));
        Assert.Equal("Não realiza sem ajuda.", competencies[0]!["description"]!.GetValue<string>());
        Assert.Equal(11, model["attitudeOptions"]!.AsArray().Count);
        Assert.Equal(before["phases"]!.ToJsonString(), model["phases"]!.ToJsonString());
        Assert.Equal(before["attendanceBands"]!.ToJsonString(), model["attendanceBands"]!.ToJsonString());

        // A single grade is refused with the interface message.
        var refused = await Call("set_evaluation_scale", new JsonObject
        {
            ["scale"] = "competencies", ["grades"] = new JsonArray(new JsonObject { ["label"] = "Domina", ["points"] = 1 })
        });
        Assert.True(refused["isError"]!.GetValue<bool>());
        Assert.Contains("2 a 11 graus", Text(refused));
    }

    [Fact]
    public async Task Admin_creates_and_edits_a_level_keeping_competency_ids()
    {
        var (host, admin, _) = await WorldAsync();
        var (_, token) = await CreateTokenAsync(_factory.ClientFor(host, admin));
        Task<JsonNode> Call(string tool, JsonObject args) => CallToolAsync(_factory, host, token, tool, args);

        var created = await Call("save_level", new JsonObject
        {
            ["name"] = "Mergulhador Básico",
            ["competencies"] = new JsonArray(
                new JsonObject { ["name"] = "Flutuação neutra", ["category"] = "Controle" },
                new JsonObject { ["name"] = "Equalização" })
        });
        Assert.True(created["isError"]?.GetValue<bool>() != true, Text(created));
        var level = Json(await Call("get_methodology", new JsonObject()))["levels"]!.AsArray()
            .Single(l => l!["name"]!.GetValue<string>() == "Mergulhador Básico")!;
        var levelId = level["id"]!.GetValue<Guid>();
        var kept = level["competencies"]![1]!["id"]!.GetValue<Guid>();

        Assert.True((await Call("save_level", new JsonObject
        {
            ["levelId"] = levelId.ToString(),
            ["competencies"] = new JsonArray(new JsonObject { ["name"] = "equalização" }, new JsonObject { ["name"] = "Retirar a máscara" })
        }))["isError"]?.GetValue<bool>() != true);

        level = Json(await Call("get_methodology", new JsonObject()))["levels"]!.AsArray()
            .Single(l => l!["id"]!.GetValue<Guid>() == levelId)!;
        Assert.Equal("Mergulhador Básico", level["name"]!.GetValue<string>());
        Assert.Equal(["equalização", "Retirar a máscara"], level["competencies"]!.AsArray().Select(c => c!["name"]!.GetValue<string>()));
        Assert.Equal(kept, level["competencies"]![0]!["id"]!.GetValue<Guid>());
    }

    [Fact]
    public async Task Teacher_cannot_change_the_methodology()
    {
        var (host, _, teacher) = await WorldAsync();
        var (_, token) = await CreateTokenAsync(_factory.ClientFor(host, teacher));

        var scale = await CallToolAsync(_factory, host, token, "set_evaluation_scale", new JsonObject
        {
            ["scale"] = "competencies", ["numericFrom"] = 1, ["numericTo"] = 5
        });
        var level = await CallToolAsync(_factory, host, token, "save_level", new JsonObject { ["name"] = "Nível X" });

        Assert.True(scale["isError"]!.GetValue<bool>());
        Assert.True(level["isError"]!.GetValue<bool>());
    }

    private async Task<(string Host, Guid Admin, Guid Teacher)> WorldAsync()
    {
        var tenant = await TenantSeeder.CreateAsync(_factory.Services, "Rede Metodologia");
        var school = await AccessSeeder.CreateSchoolAsync(_factory.Services, tenant.Id);
        var (admin, teacher) = (Guid.NewGuid(), Guid.NewGuid());
        await AccessSeeder.MakeTenantAdminAsync(_factory.Services, tenant.Id, admin);
        await AccessSeeder.AddToSchoolAsync(_factory.Services, tenant.Id, teacher, school.Id, SchoolRole.Teacher);
        return (tenant.Hosts[0].Value, admin, teacher);
    }

    public async Task DisposeAsync() => await _factory.DisposeAsync();
}
