using System.ComponentModel;
using System.Text.Json.Nodes;
using AzuliaWhiteLabel.Domain.Evaluations;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace AzuliaWhiteLabel.Api.Mcp;

/// <summary>
/// Pedagogical methodology of the client (task 075): levels with the competencies each one must master, and the
/// grading scales of the evaluation. Like the brand tools, they read the stored state first and change only what was
/// asked, so changing the scale keeps the attendance bands and phases, and editing a level keeps its competency ids.
/// </summary>
[McpServerToolType]
internal sealed class MethodologyTools(ApiLoopback api)
{
    private const string ModelPath = "/api/evaluation-model";
    private const string LevelsPath = "/api/levels?includeInactive=true";

    [McpServerTool(Name = "get_methodology", ReadOnly = true, Title = "Ver a metodologia")]
    [Description("Methodology of this client: the levels in order, with the competencies each one must master, and the "
        + "evaluation model: the grading scale of the competencies and of the attitudes (grades from the lowest to the "
        + "highest, with points and an optional description), the attitudes, the attendance bands and the phases "
        + "(a phase starts at a percent of the maximum score; the top phase means the student is ready for the next level). "
        + "Read this before changing the methodology.")]
    public async Task<string> GetMethodology(CancellationToken ct)
        => ApiLoopback.Truncate(new JsonObject
        {
            ["levels"] = await api.GetJsonAsync(LevelsPath, null, ct),
            ["evaluationModel"] = await api.GetJsonAsync(ModelPath, null, ct)
        }.ToJsonString(ApiLoopback.OutputJson));

    [McpServerTool(Name = "set_evaluation_scale", Idempotent = true, Title = "Alterar a escala de avaliação")]
    [Description("Replaces the grading scale of the competencies or of the attitudes (client admins). Give the grades "
        + "from the lowest to the highest, 2 to 11 of them, with different names, or a numeric range. Usual scales: "
        + "mastery (Ainda não 0 / Domina 1), 4-level rubric (Ainda não, Em desenvolvimento, Proficiente, Avançado: 1-4), "
        + "5-point skill performance (Não realiza … Com facilidade), concepts (Ruim, Regular, Bom, Muito bom, Ótimo), "
        + "letters (E … A) and numeric grades (0 to 10). Points add up to the total; the phase comes from the percent of "
        + "the maximum, so any scale works. Applies to evaluations started after saving; the ones in progress keep "
        + "their scale. Show the user the scale and confirm before saving.")]
    public async Task<string> SetEvaluationScale(
        [Description("competencies or attitudes.")] string scale,
        [Description("The grades, from the lowest to the highest. Omit when using numericFrom/numericTo.")]
        List<GradeInput>? grades = null,
        [Description("Numeric scale: first grade (e.g. 0). Label and points are the number.")] int? numericFrom = null,
        [Description("Numeric scale: last grade (e.g. 10). At most 11 grades.")] int? numericTo = null,
        CancellationToken ct = default)
    {
        var property = scale.Trim().ToLowerInvariant() switch
        {
            "competencies" => "competencyGrades",
            "attitudes" => "attitudeOptions",
            _ => throw new McpException("scale deve ser competencies ou attitudes.")
        };

        var model = (await api.GetJsonAsync(ModelPath, null, ct)).AsObject();
        var current = model[property]!.AsArray()
            .Select(o => (Key: o!["key"]!.GetValue<string>(), Label: o["label"]!.GetValue<string>())).ToList();

        List<GradeInput> wanted;
        if (numericFrom is { } from && numericTo is { } to)
        {
            if (to <= from || to - from + 1 > EvaluationModel.MaxGrades || from < 0)
                throw new McpException($"Intervalo numérico inválido: use de 2 a {EvaluationModel.MaxGrades} notas, a partir de 0.");
            wanted = Enumerable.Range(from, to - from + 1).Select(n => new GradeInput(n.ToString(), n, null)).ToList();
        }
        else if (grades is { Count: > 0 })
        {
            wanted = grades;
        }
        else
        {
            throw new McpException("Informe grades ou numericFrom e numericTo.");
        }

        model[property] = new JsonArray(Keyed(wanted, current).Select(g => (JsonNode)new JsonObject
        {
            ["key"] = g.Key, ["label"] = g.Grade.Label.Trim(), ["points"] = g.Grade.Points,
            ["description"] = string.IsNullOrWhiteSpace(g.Grade.Description) ? null : g.Grade.Description.Trim()
        }).ToArray());

        (await api.SendJsonAsync(HttpMethod.Put, ModelPath, model, null, ct)).EnsureSuccess();
        var saved = (await api.GetJsonAsync(ModelPath, null, ct))[property]!;
        return "Escala salva. Vale para as avaliações iniciadas a partir de agora; as já iniciadas mantêm a escala "
            + "com que começaram. Agora: " + saved.ToJsonString(ApiLoopback.OutputJson);
    }

    [McpServerTool(Name = "save_level", Title = "Criar ou alterar nível")]
    [Description("Creates a level (no levelId) or changes one (client admins), with the competencies the students must "
        + "master in it. When changing, omitted parameters keep their value; a given competency list replaces the whole "
        + "list, and competencies with the same name as before keep their history. New levels go to the end of the order.")]
    public async Task<string> SaveLevel(
        [Description("Level to change (from get_methodology). Omit to create.")] Guid? levelId = null,
        [Description("Name, up to 80 characters. Required to create.")] string? name = null,
        [Description("Competencies of the level, in order.")] List<CompetencyItem>? competencies = null,
        [Description("Whether the level is in use.")] bool? isActive = null,
        CancellationToken ct = default)
    {
        JsonObject? level = null;
        if (levelId is { } id)
        {
            level = (await api.GetJsonAsync(LevelsPath, null, ct)).AsArray()
                .SingleOrDefault(l => l!["id"]!.GetValue<Guid>() == id)?.AsObject()
                ?? throw new McpException("Nível não encontrado.");
        }
        else if (string.IsNullOrWhiteSpace(name))
        {
            throw new McpException("Informe o nome para criar o nível.");
        }

        var existing = level?["competencies"]!.AsArray()
            .Select(c => (Id: c!["id"]!.GetValue<Guid>(), Name: c["name"]!.GetValue<string>(), Category: c["category"]?.GetValue<string>()))
            .ToList() ?? [];

        var list = competencies is null
            ? existing.Select(c => (JsonNode)new JsonObject { ["id"] = c.Id, ["name"] = c.Name, ["category"] = c.Category })
            : competencies.Where(c => !string.IsNullOrWhiteSpace(c.Name)).Select(c => (JsonNode)new JsonObject
            {
                ["id"] = existing.Where(e => SameText(e.Name, c.Name)).Select(e => JsonValue.Create(e.Id)).FirstOrDefault(),
                ["name"] = c.Name.Trim(),
                ["category"] = string.IsNullOrWhiteSpace(c.Category) ? null : c.Category.Trim()
            });

        var body = new JsonObject
        {
            ["name"] = name?.Trim() ?? level!["name"]!.GetValue<string>(),
            ["audienceId"] = level?["audienceId"]?.DeepClone(),
            ["isActive"] = isActive ?? level?["isActive"]?.GetValue<bool>() ?? true,
            ["competencies"] = new JsonArray(list.ToArray())
        };

        if (levelId is { } levelToChange)
        {
            (await api.SendJsonAsync(HttpMethod.Put, $"/api/levels/{levelToChange}", body, null, ct)).EnsureSuccess();
        }
        else
        {
            var created = (await api.SendJsonAsync(HttpMethod.Post, "/api/levels", body, null, ct)).EnsureSuccess();
            levelId = JsonNode.Parse(created.Body!)!["id"]!.GetValue<Guid>();
        }

        var saved = (await api.GetJsonAsync(LevelsPath, null, ct)).AsArray().Single(l => l!["id"]!.GetValue<Guid>() == levelId);
        return "Nível salvo: " + saved!.ToJsonString(ApiLoopback.OutputJson);
    }

    /// <summary>Keeps the stored key of a grade with the same name; new grades get a key not in use.</summary>
    private static IEnumerable<(string Key, GradeInput Grade)> Keyed(List<GradeInput> grades, List<(string Key, string Label)> current)
    {
        var used = new HashSet<string>();
        var next = 1;
        foreach (var grade in grades)
        {
            var key = current.FirstOrDefault(c => SameText(c.Label, grade.Label) && !used.Contains(c.Key)).Key;
            if (key is null)
            {
                while (used.Contains($"G{next}") || current.Any(c => c.Key == $"G{next}")) next++;
                key = $"G{next}";
            }
            used.Add(key);
            yield return (key, grade);
        }
    }

    private static bool SameText(string a, string b) => string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);
}

public sealed record GradeInput(
    [property: Description("Name of the grade, e.g. Proficiente (up to 60 characters).")] string Label,
    [property: Description("Points, 0 to 1000.")] int Points,
    [property: Description("What the grade means, shown to the evaluator (optional, up to 200 characters).")] string? Description);

public sealed record CompetencyItem(
    [property: Description("What the student must master, e.g. Flutuação dorsal (up to 200 characters).")] string Name,
    [property: Description("Optional group, e.g. Respiração.")] string? Category);
