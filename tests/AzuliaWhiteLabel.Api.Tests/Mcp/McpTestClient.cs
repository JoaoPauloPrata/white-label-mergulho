using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using AzuliaWhiteLabel.Api.Mcp;
using AzuliaWhiteLabel.Api.Tests.Infrastructure;

namespace AzuliaWhiteLabel.Api.Tests.Mcp;

/// <summary>Personal tokens and JSON-RPC calls to <c>/api/mcp</c>, shared by the MCP tests.</summary>
internal static class McpTestClient
{
    public static async Task<(Guid Id, string Token)> CreateTokenAsync(HttpClient session)
    {
        var response = await session.PostAsJsonAsync("/api/me/tokens", new { name = "Claude Code", validityDays = 30 });
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, body);
        var created = JsonNode.Parse(body)!;
        return (created["id"]!.GetValue<Guid>(), created["token"]!.GetValue<string>());
    }

    public static Task<JsonNode> CallToolAsync(ApiFactory factory, string host, string token, string name, JsonObject arguments)
        => RpcAsync(factory, host, token, "tools/call", new JsonObject { ["name"] = name, ["arguments"] = arguments });

    public static async Task<JsonNode> RpcAsync(ApiFactory factory, string host, string token, string method, JsonObject? parameters)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, McpSetup.Route) { Content = JsonRpc(method, parameters) };
        request.Headers.Accept.ParseAdd("application/json");
        request.Headers.Accept.ParseAdd("text/event-stream");
        var response = await factory.ClientFor(host, token: token).SendAsync(request);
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

    public static StringContent JsonRpc(string method, JsonObject? parameters)
        => new(new JsonObject
        {
            ["jsonrpc"] = "2.0", ["id"] = 1, ["method"] = method, ["params"] = parameters ?? new JsonObject()
        }.ToJsonString(), Encoding.UTF8, "application/json");

    public static string Text(JsonNode result)
        => string.Join("\n", result["content"]!.AsArray().Select(c => c!["text"]?.GetValue<string>()));

    /// <summary>The tool output parsed as JSON, after asserting the call did not fail.</summary>
    public static JsonNode Json(JsonNode result)
    {
        Assert.True(result["isError"]?.GetValue<bool>() != true, Text(result));
        return JsonNode.Parse(Text(result))!;
    }
}
