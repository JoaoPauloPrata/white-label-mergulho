using System.ComponentModel;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace AzuliaWhiteLabel.Api.Mcp;

/// <summary>Read tools for the schedule and attendance (task 152).</summary>
[McpServerToolType]
internal sealed class ScheduleTools(ApiLoopback api, TimeProvider clock)
{
    [McpServerTool(Name = "get_week_schedule", ReadOnly = true, Title = "Ver agenda da semana")]
    [Description("Lessons of one week (Monday to Sunday) of a school: each class with its schedule (weekday 1 = Monday "
        + "… 7 = Sunday), teacher, occupancy by level and the lessons whose attendance was already taken.")]
    public async Task<string> GetWeekSchedule(
        [Description(AcademicTools.School)] Guid? schoolId = null,
        [Description("Any day of the week to show (yyyy-MM-dd). Default: this week.")] DateOnly? week = null,
        CancellationToken ct = default)
    {
        var school = await api.SchoolAsync(schoolId, ct);
        return await api.ReadAsync(ApiLoopback.WithQuery("/api/schedule", ("week", week ?? ApiLoopback.Today(clock))), school, ct);
    }

    [McpServerTool(Name = "get_attendance_report", ReadOnly = true, Title = "Ver frequência")]
    [Description("Attendance in a date range: per class (lessons recorded, attendance rate) and per student (lessons, "
        + "present, absent, rate 0–1 and consecutive absences up to the last lesson). Use it for 'attendance of class X', "
        + "'who is missing classes' and similar. Only lessons with attendance taken count. Default: the last 30 days.")]
    public async Task<string> GetAttendanceReport(
        [Description(AcademicTools.School)] Guid? schoolId = null,
        [Description("First day (yyyy-MM-dd). Default: 30 days ago.")] DateOnly? from = null,
        [Description("Last day (yyyy-MM-dd). Default: today.")] DateOnly? to = null,
        [Description("Only this class (id from list_classes).")] Guid? classGroupId = null,
        CancellationToken ct = default)
    {
        var school = await api.SchoolAsync(schoolId, ct);
        var (start, end) = Range(from, to, clock);
        return await api.ReadAsync(ApiLoopback.WithQuery("/api/reports/attendance",
            ("from", start), ("to", end), ("classGroupId", classGroupId)), school, ct);
    }

    [McpServerTool(Name = "get_attendance_sheet", ReadOnly = true, Title = "Ver chamada de uma aula")]
    [Description("The attendance sheet of one lesson: students of the class and, if the attendance was taken, who was "
        + "present or absent. The lesson is the class, the date and the start time of one of its schedules.")]
    public async Task<string> GetAttendanceSheet(
        [Description("Class id (from list_classes).")] Guid classGroupId,
        [Description("Day of the lesson (yyyy-MM-dd).")] DateOnly date,
        [Description("Start time of the lesson (HH:mm), as in the class schedule.")] TimeOnly start,
        [Description(AcademicTools.School)] Guid? schoolId = null,
        CancellationToken ct = default)
    {
        var school = await api.SchoolAsync(schoolId, ct);
        return await api.ReadAsync(ApiLoopback.WithQuery($"/api/classes/{classGroupId}/attendance",
            ("date", date), ("start", start)), school, ct);
    }

    /// <summary>A date range with defaults: the last 30 days up to today.</summary>
    internal static (DateOnly From, DateOnly To) Range(DateOnly? from, DateOnly? to, TimeProvider clock)
    {
        var end = to ?? ApiLoopback.Today(clock);
        var start = from ?? end.AddDays(-30);
        if (start > end) throw new McpException("A data inicial (from) precisa ser anterior à final (to).");
        return (start, end);
    }
}
