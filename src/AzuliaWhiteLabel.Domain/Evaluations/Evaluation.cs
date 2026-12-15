using AzuliaWhiteLabel.Domain.Common;

namespace AzuliaWhiteLabel.Domain.Evaluations;

public static class EvaluationErrors
{
    public static readonly Error NotFound = Error.NotFound("Evaluation.NotFound");
    public static readonly Error AlreadyExists = Error.Conflict("Evaluation.AlreadyExists");
    public static readonly Error InvalidTransition = Error.BusinessRule("Evaluation.InvalidTransition");
    public static readonly Error Incomplete = Error.Validation("Evaluation.Incomplete");
    public static readonly Error GradeInvalid = Error.Validation("Evaluation.GradeInvalid");
    public static readonly Error ReasonRequired = Error.Validation("Evaluation.ReasonRequired");
    public static readonly Error NotesTooLong = Error.Validation("Evaluation.NotesTooLong");
    public static readonly Error CannotApprove = Error.Forbidden("Evaluation.CannotApprove");
    public static readonly Error NotAuthor = Error.Forbidden("Evaluation.NotAuthor");
    public static readonly Error NoPendingPromotion = Error.BusinessRule("Evaluation.NoPendingPromotion");
}

/// <summary>Status flow (task 072). "Not evaluated" is the absence of an evaluation.</summary>
public enum EvaluationStatus
{
    Draft,

    /// <summary>Sent by the evaluator, waiting for approval.</summary>
    Submitted,

    /// <summary>Approved, with the level promotion waiting for confirmation by the management (task 073).</summary>
    Approved,

    /// <summary>Sent back with a reason; the evaluator redoes it (back to draft).</summary>
    Rejected,

    Completed
}

/// <param name="Grade">Key of a <see cref="EvaluationModel.CompetencyGrades"/> option, or null when not graded yet.</param>
public sealed record CompetencyScore(Guid CompetencyId, string Name, string? Grade, int Points);

public sealed record AttitudeScore(string Name, string? Option, int Points);

/// <summary>
/// Evaluation of a student in a period (task 071), scored with the model of the tenant (a copy is kept). The domain
/// computes every number; the browser only sends grades.
/// </summary>
public sealed class Evaluation : Entity
{
    private const int MaxNotes = 4000;

    private List<CompetencyScore> _competencies = [];
    private List<AttitudeScore> _attitudes = [];

    private Evaluation() { }

    public Guid TenantId { get; private set; }
    public Guid SchoolId { get; private set; }
    public Guid PeriodId { get; private set; }
    public Guid StudentId { get; private set; }
    public Guid? LevelId { get; private set; }
    public Guid? ClassGroupId { get; private set; }
    public Guid EvaluatorId { get; private set; }
    public EvaluationStatus Status { get; private set; }
    public EvaluationModel Model { get; private set; } = null!;
    public IReadOnlyList<CompetencyScore> Competencies => _competencies;
    public IReadOnlyList<AttitudeScore> Attitudes => _attitudes;
    public int Lessons { get; private set; }
    public int Attended { get; private set; }
    public int AttendancePoints { get; private set; }
    public int TotalPoints { get; private set; }
    public int MaxPoints { get; private set; }
    public int Percent { get; private set; }
    public int Phase { get; private set; }
    public string? Notes { get; private set; }
    public Guid? ReviewerId { get; private set; }
    public string? ReviewerNotes { get; private set; }
    public DateTimeOffset? ReviewedAt { get; private set; }
    public bool PendingPromotion { get; private set; }
    public DateTimeOffset? SubmittedAt { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public bool ReachedTopPhase => Phase >= Model.TopPhase;

    /// <param name="competencies">Competencies of the student's level, in order (id and name are kept as a copy).</param>
    public static Evaluation Start(Guid tenantId, Guid schoolId, Guid periodId, Guid studentId, Guid? levelId,
        Guid? classGroupId, Guid evaluatorId, EvaluationModel model, IReadOnlyList<(Guid Id, string Name)> competencies,
        int lessons, int attended, DateTimeOffset now)
    {
        var evaluation = new Evaluation
        {
            Id = Guid.CreateVersion7(), TenantId = tenantId, SchoolId = schoolId, PeriodId = periodId, StudentId = studentId,
            LevelId = levelId, ClassGroupId = classGroupId, EvaluatorId = evaluatorId, Status = EvaluationStatus.Draft,
            Model = model, Lessons = lessons, Attended = Math.Min(attended, lessons), CreatedAt = now, UpdatedAt = now,
            _competencies = competencies.Select(c => new CompetencyScore(c.Id, c.Name, null, 0)).ToList(),
            _attitudes = model.Attitudes.Select(a => new AttitudeScore(a, null, 0)).ToList()
        };
        evaluation.Recalculate();
        return evaluation;
    }

    public static Evaluation Restore(Guid id, Guid tenantId, Guid schoolId, Guid periodId, Guid studentId, Guid? levelId,
        Guid? classGroupId, Guid evaluatorId, EvaluationStatus status, EvaluationModel model,
        IEnumerable<CompetencyScore> competencies, IEnumerable<AttitudeScore> attitudes, int lessons, int attended,
        int attendancePoints, int totalPoints, int maxPoints, int percent, int phase, string? notes, Guid? reviewerId,
        string? reviewerNotes, DateTimeOffset? reviewedAt, bool pendingPromotion, DateTimeOffset? submittedAt,
        DateTimeOffset createdAt, DateTimeOffset updatedAt) => new()
    {
        Id = id, TenantId = tenantId, SchoolId = schoolId, PeriodId = periodId, StudentId = studentId, LevelId = levelId,
        ClassGroupId = classGroupId, EvaluatorId = evaluatorId, Status = status, Model = model,
        _competencies = competencies.ToList(), _attitudes = attitudes.ToList(), Lessons = lessons, Attended = attended,
        AttendancePoints = attendancePoints, TotalPoints = totalPoints, MaxPoints = maxPoints, Percent = percent, Phase = phase,
        Notes = notes, ReviewerId = reviewerId, ReviewerNotes = reviewerNotes, ReviewedAt = reviewedAt,
        PendingPromotion = pendingPromotion, SubmittedAt = submittedAt, CreatedAt = createdAt, UpdatedAt = updatedAt
    };

    /// <summary>Grades from the form. Only drafts (and rejected ones, which go back to draft) can change.</summary>
    public Result Grade(IReadOnlyDictionary<Guid, string?> competencyGrades, IReadOnlyList<string?> attitudeOptions,
        string? notes, int lessons, int attended, DateTimeOffset now)
    {
        if (Status is not (EvaluationStatus.Draft or EvaluationStatus.Rejected))
            return Result.Failure(EvaluationErrors.InvalidTransition);
        if (notes is { Length: > MaxNotes }) return Result.Failure(EvaluationErrors.NotesTooLong);

        var competencies = new List<CompetencyScore>();
        foreach (var item in _competencies)
        {
            var grade = competencyGrades.GetValueOrDefault(item.CompetencyId);
            var option = grade is null ? null : Model.CompetencyGrades.FirstOrDefault(g => g.Key == grade);
            if (grade is not null && option is null) return Result.Failure(EvaluationErrors.GradeInvalid);
            competencies.Add(item with { Grade = option?.Key, Points = option?.Points ?? 0 });
        }

        var attitudes = new List<AttitudeScore>();
        for (var i = 0; i < _attitudes.Count; i++)
        {
            var key = i < attitudeOptions.Count ? attitudeOptions[i] : null;
            var option = key is null ? null : Model.AttitudeOptions.FirstOrDefault(o => o.Key == key);
            if (key is not null && option is null) return Result.Failure(EvaluationErrors.GradeInvalid);
            attitudes.Add(_attitudes[i] with { Option = option?.Key, Points = option?.Points ?? 0 });
        }

        _competencies = competencies;
        _attitudes = attitudes;
        Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        Lessons = lessons;
        Attended = Math.Min(attended, lessons);
        Status = EvaluationStatus.Draft;
        UpdatedAt = now;
        Recalculate();
        return Result.Success();
    }

    /// <summary>Sends for approval; every competency and attitude must be graded.</summary>
    public Result Submit(DateTimeOffset now)
    {
        if (Status != EvaluationStatus.Draft) return Result.Failure(EvaluationErrors.InvalidTransition);
        if (_competencies.Any(c => c.Grade is null) || _attitudes.Any(a => a.Option is null))
            return Result.Failure(EvaluationErrors.Incomplete);

        Status = EvaluationStatus.Submitted;
        SubmittedAt = now;
        UpdatedAt = now;
        return Result.Success();
    }

    /// <summary>
    /// Approves. Reaching the top phase means a level promotion: decided at once by the management
    /// (<paramref name="approverManages"/>), or left pending when the evaluator approves the own evaluation.
    /// Returns whether the student must be promoted now.
    /// </summary>
    public Result<bool> Approve(Guid reviewerId, bool approverManages, string? notes, DateTimeOffset now)
    {
        if (Status != EvaluationStatus.Submitted) return Result.Failure<bool>(EvaluationErrors.InvalidTransition);

        ReviewerId = reviewerId;
        ReviewerNotes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        ReviewedAt = now;
        UpdatedAt = now;

        var promoteNow = ReachedTopPhase && approverManages;
        PendingPromotion = ReachedTopPhase && !approverManages;
        Status = PendingPromotion ? EvaluationStatus.Approved : EvaluationStatus.Completed;
        return Result.Success(promoteNow);
    }

    public Result Reject(Guid reviewerId, string reason, DateTimeOffset now)
    {
        if (Status != EvaluationStatus.Submitted) return Result.Failure(EvaluationErrors.InvalidTransition);
        if (string.IsNullOrWhiteSpace(reason)) return Result.Failure(EvaluationErrors.ReasonRequired);
        if (reason.Length > 2000) return Result.Failure(EvaluationErrors.NotesTooLong);

        Status = EvaluationStatus.Rejected;
        ReviewerId = reviewerId;
        ReviewerNotes = reason.Trim();
        ReviewedAt = now;
        UpdatedAt = now;
        return Result.Success();
    }

    /// <summary>The management confirms (or declines) the promotion left pending by a self-approval.</summary>
    public Result DecidePromotion(DateTimeOffset now)
    {
        if (Status != EvaluationStatus.Approved || !PendingPromotion) return Result.Failure(EvaluationErrors.NoPendingPromotion);
        PendingPromotion = false;
        Status = EvaluationStatus.Completed;
        UpdatedAt = now;
        return Result.Success();
    }

    private void Recalculate()
    {
        AttendancePoints = Model.AttendancePoints(Lessons, Attended);
        TotalPoints = _competencies.Sum(c => c.Points) + AttendancePoints + _attitudes.Sum(a => a.Points);
        MaxPoints = Model.MaxPoints(_competencies.Count);
        Percent = MaxPoints == 0 ? 0 : (int)Math.Round(TotalPoints * 100.0 / MaxPoints, MidpointRounding.AwayFromZero);
        Phase = Model.PhaseFor(Percent);
    }
}
