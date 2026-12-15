using AzuliaWhiteLabel.Domain.Evaluations;

namespace AzuliaWhiteLabel.Application.Evaluations;

/// <summary>Scoring model of the request tenant (default when never saved).</summary>
public interface IEvaluationModelRepository
{
    Task<EvaluationModel> GetAsync(CancellationToken ct);
    Task SaveAsync(EvaluationModel model, CancellationToken ct);
}

/// <summary>Write side of <see cref="Evaluation"/> in the request tenant.</summary>
public interface IEvaluationRepository
{
    Task<Evaluation?> GetAsync(Guid id, CancellationToken ct);
    Task<Guid?> FindAsync(Guid periodId, Guid studentId, CancellationToken ct);

    /// <summary>Fails with <see cref="EvaluationErrors.AlreadyExists"/> when the student already has one in the period.</summary>
    Task<Domain.Common.Result> AddAsync(Evaluation evaluation, CancellationToken ct);

    Task UpdateAsync(Evaluation evaluation, CancellationToken ct);
}

public interface ILevelHistoryRepository
{
    Task AddAsync(Guid studentId, Guid? fromLevelId, Guid? toLevelId, Guid? evaluationId, Guid changedBy, DateTimeOffset at,
        CancellationToken ct);
}

public interface IEvaluationQueries
{
    /// <summary>Lessons recorded for the student between the dates and how many were attended.</summary>
    Task<(int Lessons, int Attended)> AttendanceAsync(Guid studentId, DateOnly from, DateOnly to, CancellationToken ct);

    /// <summary>Students visible to the user with their evaluation in the period (or none).</summary>
    Task<IReadOnlyList<EvaluationListItemDto>> ListAsync(Guid periodId, EvaluationFilter filter, CancellationToken ct);

    Task<EvaluationDto?> GetAsync(Guid id, CancellationToken ct);

    /// <summary>Evaluations of one student, newest first (student profile, task 046).</summary>
    Task<IReadOnlyList<EvaluationSummaryDto>> ForStudentAsync(Guid studentId, CancellationToken ct);
}

/// <param name="Status">camelCase status, "notEvaluated", or null for all.</param>
public sealed record EvaluationFilter(Guid? ClassGroupId, string? Status, string? Search);

/// <param name="Status">camelCase status, or "notEvaluated".</param>
public sealed record EvaluationListItemDto(
    Guid StudentId, string StudentName, string? LevelName, string? ClassName, Guid? EvaluationId, string Status,
    int? Percent, int? Phase, bool PendingPromotion, Guid? EvaluatorId, string? EvaluatorName, DateTimeOffset? UpdatedAt);

public sealed record EvaluationDto(
    Guid Id, Guid StudentId, string StudentName, string? LevelName, Guid PeriodId, string PeriodName, Guid EvaluatorId,
    string? EvaluatorName, string Status, EvaluationModel Model, IReadOnlyList<CompetencyScore> Competencies,
    IReadOnlyList<AttitudeScore> Attitudes, int Lessons, int Attended, int AttendancePoints, int TotalPoints, int MaxPoints,
    int Percent, int Phase, int TopPhase, string? Notes, string? ReviewerName, string? ReviewerNotes, DateTimeOffset? ReviewedAt,
    bool PendingPromotion, DateTimeOffset UpdatedAt);

public sealed record EvaluationSummaryDto(
    Guid Id, string PeriodName, string? LevelName, string Status, int Percent, int Phase, DateTimeOffset UpdatedAt);
