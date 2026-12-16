using AzuliaWhiteLabel.Domain.Attendance;
using AzuliaWhiteLabel.Domain.Common;
using Mediator;

namespace AzuliaWhiteLabel.Application.Dashboard;

public interface IDashboardQueries
{
    /// <summary>Indicators of the active school within the visibility of the user (teacher: own classes).</summary>
    Task<SchoolDashboardDto> SchoolAsync(DateOnly from, DateOnly to, DateOnly today, bool includeTeachers, CancellationToken ct);

    /// <summary>Indicators of every school of the tenant (admins).</summary>
    Task<NetworkDashboardDto> NetworkAsync(DateOnly from, DateOnly to, CancellationToken ct);
}

/// <param name="ActivePeriod">Active evaluation period, for the "active period" filter.</param>
/// <param name="Evaluations">Status → number of students in the active period ("notEvaluated" included).</param>
/// <param name="ByLevel">Level name ("" for no level) → active students.</param>
/// <param name="ByPhase">Phase → students, from the evaluations of the active period.</param>
/// <param name="NewStudents">Month ("yyyy-MM") → students created in the range.</param>
public sealed record SchoolDashboardDto(
    int ActiveStudents, int Classes, int Capacity, int Occupied, int RenewalsSoon, PeriodRefDto? ActivePeriod,
    IReadOnlyDictionary<string, int> Evaluations, IReadOnlyDictionary<string, int> ByLevel, IReadOnlyDictionary<string, int> ByPhase,
    IReadOnlyList<ClassIndicatorDto> ClassIndicators, IReadOnlyList<StudentAlertDto> LowAttendance,
    IReadOnlyList<TeacherIndicatorDto> Teachers, IReadOnlyDictionary<string, int> NewStudents);

public sealed record PeriodRefDto(Guid Id, string Name, DateOnly StartDate, DateOnly EndDate);

/// <param name="AttendanceRate">Present ÷ recorded in the range (null without recorded lessons).</param>
public sealed record ClassIndicatorDto(Guid Id, string Name, int? Capacity, int Enrolled, double? AttendanceRate);

public sealed record StudentAlertDto(Guid StudentId, string Name, int Lessons, double Rate);

public sealed record TeacherIndicatorDto(
    Guid UserId, string Name, int Classes, int Students, double? AttendanceRate, int EvaluationsDone, int EvaluationsExpected);

public sealed record NetworkDashboardDto(
    IReadOnlyList<SchoolIndicatorDto> Schools, NetworkTotalsDto Totals, IReadOnlyDictionary<string, int> NewStudents);

public sealed record SchoolIndicatorDto(
    Guid Id, string Name, string Kind, string Status, int ActiveStudents, int Classes, int EvaluationsDone,
    int EvaluationsExpected);

public sealed record NetworkTotalsDto(
    int ActiveSchools, int LicensedSchools, int ActiveStudents, int Classes, int EvaluationsDone, int EvaluationsExpected,
    int CertifiedMembers = 0);

public sealed record GetSchoolDashboardQuery(DateOnly From, DateOnly To) : IQuery<Result<SchoolDashboardDto>>;
public sealed record GetNetworkDashboardQuery(DateOnly From, DateOnly To) : IQuery<Result<NetworkDashboardDto>>;

internal sealed class GetSchoolDashboardHandler(IDashboardQueries queries, Common.Interfaces.ISchoolScope scope, TimeProvider clock)
    : IQueryHandler<GetSchoolDashboardQuery, Result<SchoolDashboardDto>>
{
    public async ValueTask<Result<SchoolDashboardDto>> Handle(GetSchoolDashboardQuery query, CancellationToken ct)
    {
        if (query.To < query.From) return Result.Failure<SchoolDashboardDto>(AttendanceErrors.RangeInvalid);
        var today = DateOnly.FromDateTime(clock.GetUtcNow().ToOffset(TimeSpan.FromHours(-3)).DateTime);
        // Teacher performance is a management view: teachers only see their own numbers elsewhere.
        var includeTeachers = scope.Has(Domain.Access.Permission.ViewReports);
        return Result.Success(await queries.SchoolAsync(query.From, query.To, today, includeTeachers, ct));
    }
}

internal sealed class GetNetworkDashboardHandler(IDashboardQueries queries, Certification.ICertificationStore certification)
    : IQueryHandler<GetNetworkDashboardQuery, Result<NetworkDashboardDto>>
{
    public async ValueTask<Result<NetworkDashboardDto>> Handle(GetNetworkDashboardQuery query, CancellationToken ct)
    {
        if (query.To < query.From) return Result.Failure<NetworkDashboardDto>(AttendanceErrors.RangeInvalid);
        var dto = await queries.NetworkAsync(query.From, query.To, ct);
        // Certified members of the track (task 084): total, not limited to the range.
        return Result.Success(dto with { Totals = dto.Totals with { CertifiedMembers = await certification.CertifiedCountAsync(ct) } });
    }
}
