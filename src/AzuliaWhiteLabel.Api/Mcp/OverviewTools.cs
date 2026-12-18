using System.ComponentModel;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace AzuliaWhiteLabel.Api.Mcp;

/// <summary>
/// Read tools for the dashboards, schools, evaluations, team, wall, library and notifications (task 152).
/// </summary>
[McpServerToolType]
internal sealed class OverviewTools(ApiLoopback api, TimeProvider clock)
{
    private static readonly HashSet<string> ContentSections = ["library", "tools", "updates"];

    [McpServerTool(Name = "get_school_dashboard", ReadOnly = true, Title = "Ver painel da escola")]
    [Description("Indicators of one school: active students, classes, capacity and occupied places, re-enrollments due "
        + "soon, evaluations of the active period by status, students by level, attendance rate per class, students "
        + "with low attendance, teachers (for managers) and new students per month. A teacher sees only their classes. "
        + "The range (default: last 30 days) applies to attendance and new students.")]
    public async Task<string> GetSchoolDashboard(
        [Description(AcademicTools.School)] Guid? schoolId = null,
        [Description("First day (yyyy-MM-dd). Default: 30 days ago.")] DateOnly? from = null,
        [Description("Last day (yyyy-MM-dd). Default: today.")] DateOnly? to = null,
        CancellationToken ct = default)
    {
        var school = await api.SchoolAsync(schoolId, ct);
        var (start, end) = ScheduleTools.Range(from, to, clock);
        return await api.ReadAsync(ApiLoopback.WithQuery("/api/dashboard/school", ("from", start), ("to", end)), school, ct);
    }

    [McpServerTool(Name = "get_network_dashboard", ReadOnly = true, Title = "Ver painel da rede")]
    [Description("Client admins: every school with its status, active students, classes and evaluations done/expected, "
        + "the network totals and new students per month in the range (default: last 30 days).")]
    public async Task<string> GetNetworkDashboard(
        [Description("First day (yyyy-MM-dd). Default: 30 days ago.")] DateOnly? from = null,
        [Description("Last day (yyyy-MM-dd). Default: today.")] DateOnly? to = null,
        CancellationToken ct = default)
    {
        var (start, end) = ScheduleTools.Range(from, to, clock);
        return await api.ReadAsync(ApiLoopback.WithQuery("/api/dashboard/network", ("from", start), ("to", end)), null, ct);
    }

    [McpServerTool(Name = "list_schools", ReadOnly = true, Title = "Listar escolas")]
    [Description("Client admins: all schools of the network with city, status and managers. Other users: get_my_context "
        + "already lists their schools.")]
    public Task<string> ListSchools(
        [Description("Part of the name.")] string? search = null,
        CancellationToken ct = default)
        => api.ReadAsync(ApiLoopback.WithQuery("/api/schools", ("search", search)), null, ct);

    [McpServerTool(Name = "list_evaluation_periods", ReadOnly = true, Title = "Listar períodos de avaliação")]
    [Description("Evaluation periods of a school, with dates and which one is active.")]
    public async Task<string> ListEvaluationPeriods(
        [Description(AcademicTools.School)] Guid? schoolId = null,
        CancellationToken ct = default)
        => await api.ReadAsync("/api/school/evaluation-periods", await api.SchoolAsync(schoolId, ct), ct);

    [McpServerTool(Name = "list_evaluations", ReadOnly = true, Title = "Listar avaliações")]
    [Description("Students and their evaluation in one period (default: the active one): status (notEvaluated, draft, "
        + "submitted, approved, rejected, completed), score percent, phase, evaluator and promotions pending.")]
    public async Task<string> ListEvaluations(
        [Description(AcademicTools.School)] Guid? schoolId = null,
        [Description("Period id (from list_evaluation_periods). Default: the active period.")] Guid? periodId = null,
        [Description("Only students of this class.")] Guid? classGroupId = null,
        [Description("Only this status: notEvaluated, draft, submitted, approved, rejected or completed.")] string? status = null,
        [Description("Part of the student's name.")] string? search = null,
        CancellationToken ct = default)
    {
        var school = await api.SchoolAsync(schoolId, ct);
        return await api.ReadAsync(ApiLoopback.WithQuery("/api/evaluations",
            ("periodId", periodId), ("classGroupId", classGroupId), ("status", status), ("search", search)), school, ct);
    }

    [McpServerTool(Name = "get_evaluation", ReadOnly = true, Title = "Ver avaliação")]
    [Description("One evaluation with the grade of each competency, attitudes, notes and status.")]
    public async Task<string> GetEvaluation(
        [Description("Evaluation id (evaluationId from list_evaluations).")] Guid evaluationId,
        [Description(AcademicTools.School)] Guid? schoolId = null,
        CancellationToken ct = default)
        => await api.ReadAsync($"/api/evaluations/{evaluationId}", await api.SchoolAsync(schoolId, ct), ct);

    [McpServerTool(Name = "list_team", ReadOnly = true, Title = "Listar equipe")]
    [Description("People working in a school (managers, coordinators, teachers…) with role and status.")]
    public async Task<string> ListTeam(
        [Description(AcademicTools.School)] Guid? schoolId = null,
        CancellationToken ct = default)
        => await api.ReadAsync("/api/team/members", await api.SchoolAsync(schoolId, ct), ct);

    [McpServerTool(Name = "list_wall_posts", ReadOnly = true, Title = "Ver mural")]
    [Description("Posts of the school wall in one month, with likes and comments.")]
    public async Task<string> ListWallPosts(
        [Description(AcademicTools.School)] Guid? schoolId = null,
        [Description("Any day of the month (yyyy-MM-dd). Default: this month.")] DateOnly? month = null,
        CancellationToken ct = default)
    {
        var school = await api.SchoolAsync(schoolId, ct);
        return await api.ReadAsync(ApiLoopback.WithQuery("/api/wall", ("month", month ?? ApiLoopback.Today(clock))), school, ct);
    }

    [McpServerTool(Name = "list_library", ReadOnly = true, Title = "Ver biblioteca")]
    [Description("Contents for the staff: section library (materials), tools or updates, with categories, folders and "
        + "items. Files are opened in the web interface.")]
    public async Task<string> ListLibrary(
        [Description("library, tools or updates.")] string section = "library",
        [Description(AcademicTools.School)] Guid? schoolId = null,
        [Description("Part of the title.")] string? search = null,
        CancellationToken ct = default)
    {
        var key = section.Trim().ToLowerInvariant();
        if (!ContentSections.Contains(key)) throw new McpException("section deve ser library, tools ou updates.");
        var school = await api.SchoolAsync(schoolId, ct);
        return await api.ReadAsync(ApiLoopback.WithQuery($"/api/content/{key}", ("search", search)), school, ct);
    }

    [McpServerTool(Name = "list_notifications", ReadOnly = true, Title = "Ver notificações")]
    [Description("The user's notifications, newest first (renewals due, evaluations to approve…).")]
    public Task<string> ListNotifications(
        [Description("Only the unread ones.")] bool unreadOnly = false,
        [Description("How many, up to 100 (default 20).")] int limit = 20,
        CancellationToken ct = default)
        => api.ReadAsync(ApiLoopback.WithQuery("/api/notifications",
            ("unreadOnly", unreadOnly), ("limit", Math.Clamp(limit, 1, 100))), null, ct);
}
