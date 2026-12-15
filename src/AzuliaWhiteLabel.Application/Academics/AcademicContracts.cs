using AzuliaWhiteLabel.Domain.Academics;

namespace AzuliaWhiteLabel.Application.Academics;

/// <summary>Write side of <see cref="Audience"/> (tenant level).</summary>
public interface IAudienceRepository
{
    Task<Audience?> GetAsync(Guid id, CancellationToken ct);
    Task<bool> NameExistsAsync(string name, Guid? exceptId, CancellationToken ct);
    Task<int> NextOrderAsync(CancellationToken ct);
    Task<bool> IsInUseAsync(Guid id, CancellationToken ct);
    Task AddAsync(Audience audience, CancellationToken ct);
    Task UpdateAsync(Audience audience, CancellationToken ct);
    Task DeleteAsync(Guid id, CancellationToken ct);
}

/// <summary>Write side of <see cref="Level"/> with its competencies (tenant level).</summary>
public interface ILevelRepository
{
    Task<Level?> GetAsync(Guid id, CancellationToken ct);
    Task<IReadOnlyList<Level>> ListAsync(CancellationToken ct);
    Task<bool> NameExistsAsync(string name, Guid? exceptId, CancellationToken ct);
    Task AddAsync(Level level, CancellationToken ct);
    Task UpdateAsync(Level level, CancellationToken ct);
}

/// <summary>Write side of <see cref="EvaluationPeriod"/> of the request tenant.</summary>
public interface IEvaluationPeriodRepository
{
    Task<EvaluationPeriod?> GetAsync(Guid id, CancellationToken ct);
    Task<EvaluationPeriod?> GetActiveAsync(Guid schoolId, CancellationToken ct);

    /// <summary>Fails with <see cref="EvaluationPeriodErrors.ConcurrentChange"/> if another active period appeared.</summary>
    Task<Domain.Common.Result> AddAsync(EvaluationPeriod period, CancellationToken ct);

    Task UpdateAsync(EvaluationPeriod period, CancellationToken ct);
}

/// <summary>Platform job: closes the expired periods of every tenant (task 031/033).</summary>
public interface IEvaluationPeriodMaintenance
{
    Task<int> CloseExpiredAsync(DateOnly today, DateTimeOffset now, CancellationToken ct);
}

public interface ISchoolSettingsRepository
{
    Task<SchoolSettings> GetAsync(Guid schoolId, CancellationToken ct);
    Task SaveAsync(SchoolSettings settings, CancellationToken ct);
}

public interface IAcademicQueries
{
    Task<IReadOnlyList<AudienceDto>> ListAudiencesAsync(CancellationToken ct);
    Task<IReadOnlyList<LevelDto>> ListLevelsAsync(bool includeInactive, CancellationToken ct);
    Task<IReadOnlyList<EvaluationPeriodDto>> ListPeriodsAsync(Guid schoolId, CancellationToken ct);
}

public sealed record AudienceDto(Guid Id, string Name, int Order);

public sealed record CompetencyDto(Guid Id, string Name, string? Category);

public sealed record LevelDto(
    Guid Id, string Name, Guid? AudienceId, int Order, bool IsActive, IReadOnlyList<CompetencyDto> Competencies);

public sealed record EvaluationPeriodDto(
    Guid Id, string Name, DateOnly StartDate, DateOnly EndDate, bool IsActive, DateTimeOffset? ClosedAt);

public sealed record SchoolSettingsDto(bool TeacherCanApproveEvaluations, IReadOnlyDictionary<string, bool> Notifications, int RenewalWarningDays);
