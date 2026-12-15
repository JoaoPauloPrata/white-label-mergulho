using AzuliaWhiteLabel.Domain.Common;

namespace AzuliaWhiteLabel.Domain.Academics;

public static class EvaluationPeriodErrors
{
    public static readonly Error NameInvalid = Error.Validation("EvaluationPeriod.NameInvalid");
    public static readonly Error DatesInvalid = Error.Validation("EvaluationPeriod.DatesInvalid");
    public static readonly Error NotFound = Error.NotFound("EvaluationPeriod.NotFound");
    public static readonly Error AlreadyClosed = Error.BusinessRule("EvaluationPeriod.AlreadyClosed");

    /// <summary>Another period became active at the same time (concurrent creation).</summary>
    public static readonly Error ConcurrentChange = Error.Conflict("EvaluationPeriod.ConcurrentChange");

    public static readonly Error NoActivePeriod = Error.BusinessRule("EvaluationPeriod.NoActivePeriod");
}

/// <summary>Window in which evaluations are made (task 031). One active period per school.</summary>
public sealed class EvaluationPeriod : Entity
{
    private EvaluationPeriod() { }

    public Guid TenantId { get; private set; }
    public Guid SchoolId { get; private set; }
    public string Name { get; private set; } = null!;
    public DateOnly StartDate { get; private set; }
    public DateOnly EndDate { get; private set; }
    public bool IsActive { get; private set; }
    public DateTimeOffset? ClosedAt { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public static Result<EvaluationPeriod> Open(Guid tenantId, Guid schoolId, string name, DateOnly start, DateOnly end,
        DateTimeOffset now)
    {
        var trimmed = name?.Trim() ?? string.Empty;
        if (trimmed.Length is 0 or > 80) return Result.Failure<EvaluationPeriod>(EvaluationPeriodErrors.NameInvalid);
        if (end <= start) return Result.Failure<EvaluationPeriod>(EvaluationPeriodErrors.DatesInvalid);

        return Result.Success(new EvaluationPeriod
        {
            Id = Guid.CreateVersion7(), TenantId = tenantId, SchoolId = schoolId, Name = trimmed, StartDate = start,
            EndDate = end, IsActive = true, CreatedAt = now
        });
    }

    public static EvaluationPeriod Restore(Guid id, Guid tenantId, Guid schoolId, string name, DateOnly start, DateOnly end,
        bool isActive, DateTimeOffset? closedAt, DateTimeOffset createdAt) => new()
    {
        Id = id, TenantId = tenantId, SchoolId = schoolId, Name = name, StartDate = start, EndDate = end,
        IsActive = isActive, ClosedAt = closedAt, CreatedAt = createdAt
    };

    public Result Close(DateTimeOffset now)
    {
        if (!IsActive) return Result.Failure(EvaluationPeriodErrors.AlreadyClosed);
        IsActive = false;
        ClosedAt = now;
        return Result.Success();
    }
}

/// <summary>Settings of one school (task 030).</summary>
public sealed class SchoolSettings
{
    private readonly Dictionary<string, bool> _notifications = [];

    private SchoolSettings() { }

    public Guid TenantId { get; private set; }
    public Guid SchoolId { get; private set; }

    /// <summary>Teachers may approve evaluations (Azulia: teacher_can_approve_progression).</summary>
    public bool TeacherCanApproveEvaluations { get; private set; }

    /// <summary>Days before the re-enrollment date that the school is warned (task 047).</summary>
    public int RenewalWarningDays { get; private set; } = DefaultRenewalWarningDays;

    public const int DefaultRenewalWarningDays = 10;

    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>Notification type → enabled. Types not listed are enabled (task 110 reads this).</summary>
    public IReadOnlyDictionary<string, bool> Notifications => _notifications;

    public static SchoolSettings Default(Guid tenantId, Guid schoolId, DateTimeOffset now) => new()
    {
        TenantId = tenantId, SchoolId = schoolId, UpdatedAt = now
    };

    public static SchoolSettings Restore(Guid tenantId, Guid schoolId, bool teacherCanApprove,
        IReadOnlyDictionary<string, bool> notifications, DateTimeOffset updatedAt, int renewalWarningDays = DefaultRenewalWarningDays)
    {
        var settings = new SchoolSettings
        {
            TenantId = tenantId, SchoolId = schoolId, TeacherCanApproveEvaluations = teacherCanApprove, UpdatedAt = updatedAt,
            RenewalWarningDays = renewalWarningDays
        };
        foreach (var (key, value) in notifications) settings._notifications[key] = value;
        return settings;
    }

    public bool IsNotificationEnabled(string type) => !_notifications.TryGetValue(type, out var enabled) || enabled;

    public Result Update(bool teacherCanApprove, IReadOnlyDictionary<string, bool> notifications, int renewalWarningDays, DateTimeOffset now)
    {
        if (renewalWarningDays is < 1 or > 90) return Result.Failure(GeneralErrors.ValidationFailed);
        TeacherCanApproveEvaluations = teacherCanApprove;
        RenewalWarningDays = renewalWarningDays;
        _notifications.Clear();
        foreach (var (key, value) in notifications) _notifications[key] = value;
        UpdatedAt = now;
        return Result.Success();
    }
}
