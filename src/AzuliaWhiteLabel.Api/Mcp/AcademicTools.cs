using System.ComponentModel;
using System.Text.Json.Nodes;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace AzuliaWhiteLabel.Api.Mcp;

/// <summary>
/// Read tools for students, classes and levels (task 152). Same endpoints as the interface, so a teacher sees only
/// their classes and a guardian's contact stays hidden from whoever cannot see it.
/// </summary>
[McpServerToolType]
internal sealed class AcademicTools(ApiLoopback api)
{
    internal const string School = "School to read (id from get_my_context). Omit when the user has a single school.";

    [McpServerTool(Name = "list_students", ReadOnly = true, Title = "Listar alunos")]
    [Description("Students of a school, paginated, with level and classes. 'total' is the number of students matching "
        + "the filters: use it to answer 'how many students'. Status: active (default), inactive or all.")]
    public async Task<string> ListStudents(
        [Description(School)] Guid? schoolId = null,
        [Description("Part of the name.")] string? search = null,
        [Description("Only students enrolled in this class.")] Guid? classGroupId = null,
        [Description("Only students in this level (ids from list_levels).")] Guid? levelId = null,
        [Description("Only students without a level.")] bool? withoutLevel = null,
        [Description("active, inactive or all.")] string? status = "active",
        [Description("Page, from 1.")] int? page = null,
        [Description("Students per page, up to 100 (default 25).")] int? pageSize = null,
        CancellationToken ct = default)
    {
        var school = await api.SchoolAsync(schoolId, ct);
        var filter = status?.Trim().ToLowerInvariant() switch
        {
            null or "" or "all" => null,
            "active" or "inactive" => status.Trim().ToLowerInvariant(),
            _ => throw new McpException("status deve ser active, inactive ou all.")
        };
        return await api.ReadAsync(ApiLoopback.WithQuery("/api/students",
            ("search", search), ("classGroupId", classGroupId), ("levelId", levelId), ("withoutLevel", withoutLevel),
            ("status", filter), ("page", page), ("pageSize", pageSize)), school, ct);
    }

    [McpServerTool(Name = "get_student", ReadOnly = true, Title = "Ver aluno")]
    [Description("One student: profile (birth date, level, guardian when the user may see it, enrollments), history of "
        + "changes, notes and, when the user may see evaluations, their evaluations.")]
    public async Task<string> GetStudent(
        [Description("Student id (from list_students).")] Guid studentId,
        [Description(School)] Guid? schoolId = null,
        CancellationToken ct = default)
    {
        var school = await api.SchoolAsync(schoolId, ct);
        var result = new JsonObject
        {
            ["profile"] = await api.GetJsonAsync($"/api/students/{studentId}", school, ct),
            ["history"] = await api.GetJsonAsync($"/api/students/{studentId}/history", school, ct),
            ["notes"] = await api.GetJsonAsync($"/api/students/{studentId}/notes", school, ct)
        };

        // Evaluations need their own permission: left out, not an error, for who cannot see them.
        var evaluations = await api.SendAsync(HttpMethod.Get, $"/api/students/{studentId}/evaluations", null, school, ct);
        if (evaluations.IsSuccess && evaluations.Body is { Length: > 0 } body)
            result["evaluations"] = JsonNode.Parse(body);

        return ApiLoopback.Truncate(result.ToJsonString(ApiLoopback.OutputJson));
    }

    [McpServerTool(Name = "list_classes", ReadOnly = true, Title = "Listar turmas")]
    [Description("Classes of a school: level, teacher, location, capacity, students enrolled now (occupancy = "
        + "activeEnrollments / capacity) and weekly schedule (weekday 1 = Monday … 7 = Sunday). A teacher sees only "
        + "their classes.")]
    public async Task<string> ListClasses(
        [Description(School)] Guid? schoolId = null,
        [Description("Include inactive classes.")] bool includeInactive = false,
        CancellationToken ct = default)
    {
        var school = await api.SchoolAsync(schoolId, ct);
        return await api.ReadAsync(ApiLoopback.WithQuery("/api/classes", ("includeInactive", includeInactive)), school, ct);
    }

    [McpServerTool(Name = "get_class", ReadOnly = true, Title = "Ver turma")]
    [Description("One class with its schedule, occupancy and the list of students enrolled now.")]
    public async Task<string> GetClass(
        [Description("Class id (from list_classes).")] Guid classGroupId,
        [Description(School)] Guid? schoolId = null,
        CancellationToken ct = default)
    {
        var school = await api.SchoolAsync(schoolId, ct);
        var classes = (await api.GetJsonAsync("/api/classes?includeInactive=true", school, ct)).AsArray();
        var found = classes.FirstOrDefault(c => c!["id"]!.GetValue<Guid>() == classGroupId)
            ?? throw new McpException("Turma não encontrada nesta escola (ou fora das turmas que você pode ver).");

        var students = await api.GetJsonAsync(ApiLoopback.WithQuery("/api/students",
            ("classGroupId", classGroupId), ("status", "active"), ("pageSize", 100)), school, ct);

        return ApiLoopback.Truncate(new JsonObject
        {
            ["class"] = found.DeepClone(),
            ["students"] = students.DeepClone()
        }.ToJsonString(ApiLoopback.OutputJson));
    }

    [McpServerTool(Name = "list_levels", ReadOnly = true, Title = "Listar níveis")]
    [Description("Levels of this client (the progression students go through), with their competencies.")]
    public Task<string> ListLevels(
        [Description("Include inactive levels.")] bool includeInactive = false,
        CancellationToken ct = default)
        => api.ReadAsync(ApiLoopback.WithQuery("/api/levels", ("includeInactive", includeInactive)), null, ct);
}
