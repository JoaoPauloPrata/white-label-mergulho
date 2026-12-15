using AzuliaWhiteLabel.Api.Access;
using AzuliaWhiteLabel.Api.Http;
using AzuliaWhiteLabel.Application.Attendance;
using AzuliaWhiteLabel.Domain.Access;
using Mediator;

namespace AzuliaWhiteLabel.Api.Endpoints;

/// <summary>Schedule, attendance and attendance report of the active school (tasks 060–062).</summary>
internal sealed class AttendanceEndpoints : IEndpointGroup
{
    public void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("/schedule", async (DateOnly week, ISender s, CancellationToken ct) =>
            (await s.Send(new GetWeekScheduleQuery(week), ct)).ToHttpResult())
            .WithTags("Schedule").RequireSchool(Permission.ViewSchedule);

        var sheet = app.MapGroup("/classes/{classGroupId:guid}/attendance").WithTags("Attendance");
        sheet.MapGet("/", async (Guid classGroupId, DateOnly date, TimeOnly start, ISender s, CancellationToken ct) =>
            (await s.Send(new GetAttendanceSheetQuery(classGroupId, date, start), ct)).ToHttpResult())
            .RequireSchool(Permission.ViewSchedule);
        sheet.MapPut("/", async (Guid classGroupId, AttendanceBody b, ISender s, CancellationToken ct) =>
            (await s.Send(new TakeAttendanceCommand(classGroupId, b.Date, b.Start, b.AbsentStudentIds ?? []), ct)).ToHttpResult())
            .RequireSchool(Permission.TakeAttendance);

        app.MapGet("/reports/attendance", async (DateOnly from, DateOnly to, Guid? classGroupId, ISender s, CancellationToken ct) =>
            (await s.Send(new GetAttendanceReportQuery(from, to, classGroupId), ct)).ToHttpResult())
            .WithTags("Reports").RequireSchool(Permission.ViewSchedule);
    }

    private sealed record AttendanceBody(DateOnly Date, TimeOnly Start, IReadOnlyList<Guid>? AbsentStudentIds);
}
