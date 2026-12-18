using System.Net.Http.Headers;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using AzuliaWhiteLabel.Api.Access;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using ModelContextProtocol;

namespace AzuliaWhiteLabel.Api.Mcp;

/// <summary>
/// MCP tools act through the API's own HTTP endpoints, with the caller's credential and host. So a tool can do
/// exactly what the user can do in the interface: the same authentication, tenant resolution, access policies,
/// validation and error messages, with nothing duplicated. The request goes to this same process over loopback.
/// </summary>
internal sealed class ApiLoopback(IHttpClientFactory clients, IHttpContextAccessor accessor)
{
    public const string ClientName = "mcp-loopback";
    private const int MaxTextLength = 60_000;

    public async Task<ApiResponse> SendAsync(
        HttpMethod method, string pathAndQuery, HttpContent? content, Guid? schoolId, CancellationToken ct)
    {
        var caller = accessor.HttpContext ?? throw new InvalidOperationException("No MCP request in progress.");

        using var request = new HttpRequestMessage(method, pathAndQuery) { Content = content };
        // The host decides the tenant; Request.Host is already the client's host (forwarded headers applied).
        request.Headers.Host = caller.Request.Host.Value;
        request.Headers.Authorization = AuthenticationHeaderValue.Parse(caller.Request.Headers.Authorization.ToString());
        if (caller.Connection.RemoteIpAddress is { } ip)
            request.Headers.TryAddWithoutValidation("X-Forwarded-For", ip.ToString());
        if (schoolId is { } school)
            request.Headers.TryAddWithoutValidation(AccessPolicyExtensions.SchoolHeader, school.ToString());

        using var response = await clients.CreateClient(ClientName).SendAsync(request, ct);
        var contentType = response.Content.Headers.ContentType?.MediaType;
        var isText = contentType is null || contentType.Contains("json") || contentType.StartsWith("text/");
        var body = isText ? await response.Content.ReadAsStringAsync(ct) : null;
        var length = response.Content.Headers.ContentLength ?? (body?.Length ?? (await response.Content.ReadAsByteArrayAsync(ct)).Length);
        return new ApiResponse((int)response.StatusCode, contentType, body, length);
    }

    public Task<ApiResponse> SendJsonAsync(HttpMethod method, string path, JsonNode? body, Guid? schoolId, CancellationToken ct)
        => SendAsync(method, path,
            body is null ? null : new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json"), schoolId, ct);

    /// <summary>GET that must succeed, parsed as JSON.</summary>
    public async Task<JsonNode> GetJsonAsync(string path, Guid? schoolId, CancellationToken ct)
    {
        var response = (await SendAsync(HttpMethod.Get, path, null, schoolId, ct)).EnsureSuccess();
        return JsonNode.Parse(response.Body!)!;
    }

    /// <summary>GET that must succeed, with the JSON body as the tool output (readable accents, truncated if huge).</summary>
    public async Task<string> ReadAsync(string path, Guid? schoolId, CancellationToken ct)
    {
        var response = (await SendAsync(HttpMethod.Get, path, null, schoolId, ct)).EnsureSuccess();
        return Truncate(Readable(response.Body ?? string.Empty));
    }

    /// <summary>
    /// The school a school-scoped tool works on: the one given, or the user's only school. With several schools the
    /// assistant must choose, so the error lists them.
    /// </summary>
    public async Task<Guid> SchoolAsync(Guid? schoolId, CancellationToken ct)
    {
        if (schoolId is { } id) return id;

        var schools = (await GetJsonAsync("/api/me/schools", null, ct))["schools"]!.AsArray();
        return schools.Count switch
        {
            1 => schools[0]!["id"]!.GetValue<Guid>(),
            0 => throw new McpException("Você não tem acesso a nenhuma escola ativa neste cliente."),
            _ => throw new McpException("Informe schoolId. Escolas disponíveis: "
                + string.Join("; ", schools.Select(s => $"{s!["name"]} ({s["id"]})")))
        };
    }

    /// <summary>Path with a query string of the given values; null values are left out.</summary>
    public static string WithQuery(string path, params (string Name, object? Value)[] query)
    {
        var parts = query.Where(q => q.Value is not null).Select(q => $"{q.Name}={Uri.EscapeDataString(q.Value switch
        {
            DateOnly d => d.ToString("yyyy-MM-dd"),
            TimeOnly t => t.ToString("HH:mm"),
            bool b => b ? "true" : "false",
            _ => Convert.ToString(q.Value, System.Globalization.CultureInfo.InvariantCulture)!
        })}").ToList();
        return parts.Count == 0 ? path : $"{path}?{string.Join('&', parts)}";
    }

    /// <summary>Today in Brazil (UTC−3), the calendar the schools live by.</summary>
    public static DateOnly Today(TimeProvider clock)
        => DateOnly.FromDateTime(clock.GetUtcNow().ToOffset(TimeSpan.FromHours(-3)).DateTime);

    /// <summary>Address of this process for loopback calls: configured, or the first HTTP address Kestrel listens on.</summary>
    public static Uri BaseAddress(IServiceProvider services)
    {
        var configured = services.GetRequiredService<IConfiguration>()["Mcp:LoopbackUrl"];
        if (!string.IsNullOrWhiteSpace(configured)) return new Uri(configured);

        var address = services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()?.Addresses
            .FirstOrDefault(a => a.StartsWith("http://", StringComparison.OrdinalIgnoreCase));
        if (address is null) return new Uri("http://127.0.0.1");

        // Wildcard bindings (http://+:8080, http://[::]:8080, http://0.0.0.0:8080) are reached on 127.0.0.1.
        var port = new Uri(address.Replace("://+", "://localhost").Replace("://*", "://localhost")).Port;
        return new Uri($"http://127.0.0.1:{port}");
    }

    /// <summary>Tool output with accents as characters, so the assistant reads the texts as people see them.</summary>
    public static readonly JsonSerializerOptions OutputJson = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>A JSON response body rewritten with <see cref="OutputJson"/>; other text as it is.</summary>
    public static string Readable(string body)
    {
        try
        {
            return JsonNode.Parse(body)?.ToJsonString(OutputJson) ?? body;
        }
        catch (JsonException)
        {
            return body;
        }
    }

    public static string Truncate(string text)
        => text.Length <= MaxTextLength ? text : text[..MaxTextLength] + $"\n… (truncated, {text.Length} characters in total)";
}

internal sealed record ApiResponse(int Status, string? ContentType, string? Body, long Length)
{
    public bool IsSuccess => Status is >= 200 and < 300;

    /// <summary>Turns an API error into a tool error with the message the interface would show.</summary>
    public ApiResponse EnsureSuccess() => IsSuccess ? this : throw new McpException(ErrorText());

    public string ErrorText()
    {
        if (Body is null || !(ContentType?.Contains("json") ?? false))
            return $"HTTP {Status}.";

        try
        {
            var problem = JsonNode.Parse(Body);
            var text = new StringBuilder($"HTTP {Status}: {problem?["title"]?.GetValue<string>()}");
            if (problem?["code"]?.GetValue<string>() is { } code) text.Append($" [{code}]");
            if (problem?["errors"] is JsonObject errors)
                foreach (var (field, messages) in errors)
                    text.Append($"\n- {field}: {string.Join(" ", messages!.AsArray().Select(m => m!.GetValue<string>()))}");
            return text.ToString();
        }
        catch (JsonException)
        {
            return $"HTTP {Status}: {ApiLoopback.Truncate(Body)}";
        }
    }
}
