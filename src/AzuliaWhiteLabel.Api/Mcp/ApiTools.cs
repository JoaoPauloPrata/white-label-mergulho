using System.Collections;
using System.ComponentModel;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using AzuliaWhiteLabel.Api.Access;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Mvc.ApiExplorer;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace AzuliaWhiteLabel.Api.Mcp;

/// <summary>
/// Everything else the user can do (task 151): the catalog of API operations, read from the endpoints themselves, and
/// a call to any of them as the user. Typed read tools per module are in AcademicTools, ScheduleTools and OverviewTools (task 152).
/// </summary>
[McpServerToolType]
internal sealed class ApiTools(ApiLoopback api, IApiDescriptionGroupCollectionProvider explorer)
{
    private static readonly HashSet<string> Methods = ["GET", "POST", "PUT", "PATCH", "DELETE"];

    [McpServerTool(Name = "get_my_context", ReadOnly = true, Title = "Quem sou eu aqui")]
    [Description("Who the signed-in user is on this client and the schools they can work on, with role and "
        + "permissions. Start here: school-scoped operations need one of these school ids.")]
    public async Task<string> GetMyContext(CancellationToken ct)
        => new JsonObject
        {
            ["user"] = await api.GetJsonAsync("/api/me", null, ct),
            ["schools"] = await api.GetJsonAsync("/api/me/schools", null, ct)
        }.ToJsonString(ApiLoopback.OutputJson);

    [McpServerTool(Name = "list_api_operations", ReadOnly = true, Title = "Listar ações da plataforma")]
    [Description("Catalog of everything the platform can do (the same actions as the web interface). Without a tag: "
        + "the areas (tags) and their operations. With a tag: each operation of that area with its path and query "
        + "parameters, request body shape and who may call it. Then use call_api.")]
    public string ListApiOperations(
        [Description("Area to detail, e.g. Students. Omit to list the areas.")] string? tag = null)
    {
        var operations = Operations().ToList();
        if (string.IsNullOrWhiteSpace(tag))
        {
            var text = new StringBuilder("Areas and operations (call again with a tag for parameters and bodies):\n");
            foreach (var group in operations.GroupBy(o => o.Tag).OrderBy(g => g.Key))
            {
                text.Append($"\n## {group.Key}\n");
                foreach (var op in group) text.Append($"- {op.Method} {op.Path}  ({op.Access})\n");
            }
            return text.ToString();
        }

        var detailed = operations.Where(o => o.Tag.Equals(tag.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
        if (detailed.Count == 0)
            throw new McpException($"Área '{tag}' não encontrada. Chame list_api_operations sem tag para ver as áreas.");

        return new JsonArray(detailed.Select(op => (JsonNode)new JsonObject
        {
            ["method"] = op.Method,
            ["path"] = op.Path,
            ["access"] = op.Access,
            ["query"] = op.Query.Count == 0 ? null : new JsonObject(op.Query.Select(q =>
                KeyValuePair.Create(q.Name, (JsonNode?)JsonValue.Create(q.Type)))),
            ["body"] = op.Body?.DeepClone()
        }).ToArray()).ToJsonString(ApiLoopback.OutputJson);
    }

    [McpServerTool(Name = "call_api", Destructive = true, Title = "Executar ação da plataforma")]
    [Description("Runs one platform operation as the signed-in user, with exactly their permissions. Use "
        + "list_api_operations to find the method, path and body. Operations marked 'school' need schoolId (from "
        + "get_my_context). Errors come back with the message the interface would show.")]
    public async Task<string> CallApi(
        [Description("GET, POST, PUT, PATCH or DELETE.")] string method,
        [Description("Path with the ids filled in and an optional query string, e.g. /api/students?search=ana.")] string path,
        [Description("School the operation works on, for operations marked 'school'.")] Guid? schoolId = null,
        [Description("JSON request body, when the operation has one.")] JsonElement? body = null,
        CancellationToken ct = default)
    {
        var verb = method.Trim().ToUpperInvariant();
        if (!Methods.Contains(verb)) throw new McpException("Método inválido: use GET, POST, PUT, PATCH ou DELETE.");
        if (!IsAllowedPath(path)) throw new McpException("Caminho não permitido: use um caminho de list_api_operations.");

        var content = body is { ValueKind: not (JsonValueKind.Undefined or JsonValueKind.Null) } json
            ? new StringContent(json.GetRawText(), Encoding.UTF8, "application/json")
            : null;
        var response = await api.SendAsync(new HttpMethod(verb), path, content, schoolId, ct);
        response.EnsureSuccess();

        if (response.Body is null)
            return $"HTTP {response.Status}: arquivo {response.ContentType} ({response.Length} bytes). "
                + "Arquivos (PDF, planilhas) são baixados pela interface web.";
        return string.IsNullOrEmpty(response.Body)
            ? $"HTTP {response.Status}: feito."
            : $"HTTP {response.Status}: {ApiLoopback.Truncate(ApiLoopback.Readable(response.Body))}";
    }

    /// <summary>API paths only; never the MCP endpoint itself or token management (session only).</summary>
    internal static bool IsAllowedPath(string path)
    {
        var p = path.Trim();
        var route = p.Split('?', 2)[0].ToLowerInvariant();
        return route.StartsWith("/api/") && !route.Contains("..") && !route.Contains("//") && !route.Contains('\\')
            && !route.StartsWith("/api/mcp") && !route.StartsWith("/api/me/tokens");
    }

    private IEnumerable<Operation> Operations()
    {
        foreach (var description in explorer.ApiDescriptionGroups.Items.SelectMany(g => g.Items))
        {
            var path = "/" + (description.RelativePath ?? string.Empty).TrimStart('/');
            if (description.HttpMethod is null || !IsAllowedPath(path)) continue;

            var metadata = description.ActionDescriptor.EndpointMetadata;
            var tag = metadata.OfType<ITagsMetadata>().SelectMany(t => t.Tags).FirstOrDefault() ?? "Other";
            var query = description.ParameterDescriptions
                .Where(p => p.Source == BindingSource.Query)
                .Select(p => (p.Name, TypeName(p.Type)))
                .ToList();
            var bodyType = description.ParameterDescriptions.FirstOrDefault(p => p.Source == BindingSource.Body)?.Type;
            var isForm = description.ParameterDescriptions.Any(p => p.Source == BindingSource.FormFile || p.Source == BindingSource.Form);

            yield return new Operation(description.HttpMethod, path, tag, Access(metadata), query,
                isForm ? JsonValue.Create("multipart file upload: not available through call_api")
                    : bodyType is null ? null : Shape(bodyType, 0));
        }
    }

    private static string Access(IList<object> metadata)
    {
        if (metadata.OfType<IAllowAnonymous>().Any()) return "anonymous";
        return metadata.OfType<AccessPolicy>().LastOrDefault() switch
        {
            SchoolPolicy { Permission: { } permission } => $"school, permission {permission}",
            SchoolPolicy => "school",
            TenantAdminPolicy => "client admin",
            PlatformAdminPolicy => "platform admin",
            _ => "member"
        };
    }

    /// <summary>JSON shape of a request type: property names as the API reads them (camelCase) and simple types.</summary>
    private static JsonNode Shape(Type type, int depth)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        var simple = SimpleName(type);
        if (simple is not null) return JsonValue.Create(simple)!;
        if (depth > 3) return JsonValue.Create("object")!;

        var dictionary = type.GetInterfaces().Append(type).FirstOrDefault(i => i.IsGenericType
            && (i.GetGenericTypeDefinition() == typeof(IDictionary<,>) || i.GetGenericTypeDefinition() == typeof(IReadOnlyDictionary<,>)));
        if (dictionary is not null)
            return new JsonObject { ["<key>"] = Shape(dictionary.GetGenericArguments()[1], depth + 1) };

        if (type != typeof(string) && typeof(IEnumerable).IsAssignableFrom(type))
        {
            var element = type.IsArray ? type.GetElementType()! : type.GetGenericArguments().FirstOrDefault() ?? typeof(object);
            return new JsonArray(Shape(element, depth + 1));
        }

        var shape = new JsonObject();
        foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            var nullable = new NullabilityInfoContext().Create(property).ReadState == NullabilityState.Nullable;
            var node = Shape(property.PropertyType, depth + 1);
            shape[JsonNamingPolicy.CamelCase.ConvertName(property.Name)] =
                nullable && node is JsonValue v ? JsonValue.Create(v.GetValue<string>() + "?") : node;
        }
        return shape;
    }

    private static string TypeName(Type? type)
        => type is null ? "string" : SimpleName(Nullable.GetUnderlyingType(type) ?? type) ?? "string";

    private static string? SimpleName(Type type) => type switch
    {
        _ when type == typeof(string) => "string",
        _ when type == typeof(Guid) => "uuid",
        _ when type == typeof(bool) => "boolean",
        _ when type == typeof(int) || type == typeof(long) || type == typeof(short) => "integer",
        _ when type == typeof(decimal) || type == typeof(double) || type == typeof(float) => "number",
        _ when type == typeof(DateOnly) => "date (yyyy-MM-dd)",
        _ when type == typeof(TimeOnly) => "time (HH:mm)",
        _ when type == typeof(DateTimeOffset) || type == typeof(DateTime) => "date-time (ISO 8601)",
        _ when type.IsEnum => string.Join(" | ", Enum.GetNames(type).Select(JsonNamingPolicy.CamelCase.ConvertName)),
        _ when type == typeof(object) || type == typeof(JsonElement) => "any",
        _ => null
    };

    private sealed record Operation(
        string Method, string Path, string Tag, string Access, List<(string Name, string Type)> Query, JsonNode? Body);
}
