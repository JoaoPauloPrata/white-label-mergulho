using AzuliaWhiteLabel.Application.Classes;
using AzuliaWhiteLabel.Application.Common.Interfaces;
using AzuliaWhiteLabel.Domain.Attendance;
using AzuliaWhiteLabel.Domain.Classes;
using AzuliaWhiteLabel.Domain.Common;
using Mediator;

namespace AzuliaWhiteLabel.Application.Attendance;

/// <summary>Write side of <see cref="ClassSession"/> in the request tenant.</summary>
public interface IClassSessionRepository
{
    Task<ClassSession?> FindAsync(Guid classGroupId, DateOnly date, TimeOnly start, CancellationToken ct);

    /// <summary>Upsert by (class, date, start): concurrent saves of the same lesson end in one session.</summary>
    Task SaveAsync(ClassSession session, CancellationToken ct);
}

public interface IAttendanceQueries
{
    /// <summary>Regular active classes visible to the user, with schedule, occupancy and the levels of their students.</summary>
    Task<IReadOnlyList<ScheduleClassDto>> WeekAsync(DateOnly weekStart, CancellationToken ct);

    /// <summary>Active students of the class with the attendance already recorded for the lesson, if any.</summary>
    Task<IReadOnlyList<RosterEntryDto>> RosterAsync(Guid classGroupId, Guid? sessionId, CancellationToken ct);

    Task<AttendanceReportDto> ReportAsync(DateOnly from, DateOnly to, Guid? classGroupId, CancellationToken ct);
}

/// <param name="Levels">Level name (or null) → number of active students in it (occupancy by level).</param>
/// <param name="Sessions">Lessons of the week with attendance taken (date and start).</param>
public sealed record ScheduleClassDto(
    Guid Id, string Name, string? TeacherName, string? Location, int? Capacity, int ActiveEnrollments,
    bool HasSpecialAttention, IReadOnlyList<ScheduleDto> Schedules, IReadOnlyDictionary<string, int> Levels,
    IReadOnlyList<SessionRefDto> Sessions);

public sealed record SessionRefDto(DateOnly Date, TimeOnly Start);

public sealed record RosterEntryDto(
    Guid StudentId, string FullName, string? LevelName, bool SpecialAttention, string? Status, string? Source);

public sealed record AttendanceSheetDto(
    Guid ClassGroupId, string ClassName, DateOnly Date, TimeOnly Start, bool Taken, DateTimeOffset? TakenAt,
    IReadOnlyList<RosterEntryDto> Students);

/// <param name="Rate">Present ÷ recorded lessons (0–1), null when the student has no recorded lesson.</param>
/// <param name="ConsecutiveAbsences">Absences in a row up to the last recorded lesson of the range.</param>
public sealed record StudentAttendanceDto(
    Guid StudentId, string FullName, string ClassName, int Lessons, int Present, int Absent, double? Rate,
    int ConsecutiveAbsences);

public sealed record ClassAttendanceDto(Guid ClassGroupId, string ClassName, int Lessons, double? Rate);

public sealed record AttendanceReportDto(
    DateOnly From, DateOnly To, IReadOnlyList<ClassAttendanceDto> Classes, IReadOnlyList<StudentAttendanceDto> Students);

/// <summary>Week of lessons of the active school (task 060). <paramref name="WeekStart"/> is moved back to Monday.</summary>
public sealed record GetWeekScheduleQuery(DateOnly WeekStart) : IQuery<Result<IReadOnlyList<ScheduleClassDto>>>;

/// <summary>The attendance sheet of one lesson: who is enrolled and what was recorded.</summary>
public sealed record GetAttendanceSheetQuery(Guid ClassGroupId, DateOnly Date, TimeOnly Start) : IQuery<Result<AttendanceSheetDto>>;

/// <summary>Saves the attendance of a lesson. Students left out are recorded as present (everyone present by default).</summary>
public sealed record TakeAttendanceCommand(Guid ClassGroupId, DateOnly Date, TimeOnly Start, IReadOnlyList<Guid> AbsentStudentIds)
    : ICommand<Result>;

/// <summary>Attendance per class and student in a date range (task 062).</summary>
public sealed record GetAttendanceReportQuery(DateOnly From, DateOnly To, Guid? ClassGroupId) : IQuery<Result<AttendanceReportDto>>;

internal sealed class GetWeekScheduleHandler(IAttendanceQueries queries)
    : IQueryHandler<GetWeekScheduleQuery, Result<IReadOnlyList<ScheduleClassDto>>>
{
    public async ValueTask<Result<IReadOnlyList<ScheduleClassDto>>> Handle(GetWeekScheduleQuery query, CancellationToken ct)
    {
        var offset = ((int)query.WeekStart.DayOfWeek + 6) % 7;
        return Result.Success(await queries.WeekAsync(query.WeekStart.AddDays(-offset), ct));
    }
}

internal sealed class GetAttendanceSheetHandler(
    IClassGroupRepository groups, IClassVisibility visibility, IClassSessionRepository sessions, IAttendanceQueries queries,
    ISchoolScope scope) : IQueryHandler<GetAttendanceSheetQuery, Result<AttendanceSheetDto>>
{
    public async ValueTask<Result<AttendanceSheetDto>> Handle(GetAttendanceSheetQuery query, CancellationToken ct)
    {
        var group = await groups.GetAsync(query.ClassGroupId, ct);
        if (group is null || group.SchoolId != scope.SchoolId || group.IsHolding || !await visibility.CanSeeAsync(group.Id, ct))
            return Result.Failure<AttendanceSheetDto>(ClassGroupErrors.NotFound);

        var session = await sessions.FindAsync(group.Id, query.Date, query.Start, ct);
        var roster = await queries.RosterAsync(group.Id, session?.Id, ct);
        return Result.Success(new AttendanceSheetDto(group.Id, group.Name, query.Date, query.Start, session is not null,
            session?.TakenAt, roster));
    }
}

internal sealed class TakeAttendanceHandler(
    IClassGroupRepository groups, IClassVisibility visibility, IClassSessionRepository sessions, IAttendanceQueries queries,
    ISchoolScope scope, ICurrentUser user, TimeProvider clock) : ICommandHandler<TakeAttendanceCommand, Result>
{
    private static readonly TimeSpan Brazil = TimeSpan.FromHours(-3);

    public async ValueTask<Result> Handle(TakeAttendanceCommand command, CancellationToken ct)
    {
        var group = await groups.GetAsync(command.ClassGroupId, ct);
        if (group is null || group.SchoolId != scope.SchoolId || group.IsHolding || !await visibility.CanSeeAsync(group.Id, ct))
            return Result.Failure(ClassGroupErrors.NotFound);

        var now = clock.GetUtcNow();
        var session = await sessions.FindAsync(group.Id, command.Date, command.Start, ct);
        if (session is null)
        {
            var opened = ClassSession.Open(group, command.Date, command.Start, DateOnly.FromDateTime(now.ToOffset(Brazil).DateTime), now);
            if (opened.IsFailure) return opened;
            session = opened.Value;
        }

        var roster = await queries.RosterAsync(group.Id, session.Id, ct);
        if (command.AbsentStudentIds.Any(id => roster.All(r => r.StudentId != id)))
            return Result.Failure(AttendanceErrors.StudentNotInClass);

        var statuses = roster.ToDictionary(r => r.StudentId,
            r => command.AbsentStudentIds.Contains(r.StudentId) ? AttendanceStatus.Absent : AttendanceStatus.Present);
        session.TakeManual(user.UserId, statuses, now);
        await sessions.SaveAsync(session, ct);
        return Result.Success();
    }
}

internal sealed class GetAttendanceReportHandler(IAttendanceQueries queries)
    : IQueryHandler<GetAttendanceReportQuery, Result<AttendanceReportDto>>
{
    public async ValueTask<Result<AttendanceReportDto>> Handle(GetAttendanceReportQuery query, CancellationToken ct)
    {
        if (query.To < query.From || query.To.DayNumber - query.From.DayNumber > 366)
            return Result.Failure<AttendanceReportDto>(AttendanceErrors.RangeInvalid);
        return Result.Success(await queries.ReportAsync(query.From, query.To, query.ClassGroupId, ct));
    }
}
