using AzuliaWhiteLabel.Domain.Common;

namespace AzuliaWhiteLabel.Domain.Classes;

public static class ClassGroupErrors
{
    public static readonly Error NameInvalid = Error.Validation("ClassGroup.NameInvalid");
    public static readonly Error CapacityInvalid = Error.Validation("ClassGroup.CapacityInvalid");
    public static readonly Error LocationInvalid = Error.Validation("ClassGroup.LocationInvalid");
    public static readonly Error ScheduleInvalid = Error.Validation("ClassGroup.ScheduleInvalid");
    public static readonly Error NotFound = Error.NotFound("ClassGroup.NotFound");
    public static readonly Error HoldingNotEditable = Error.BusinessRule("ClassGroup.HoldingNotEditable");
    public static readonly Error Inactive = Error.BusinessRule("ClassGroup.Inactive");
    public static readonly Error TeacherInvalid = Error.Validation("ClassGroup.TeacherInvalid");
    public static readonly Error CoordinatorInvalid = Error.Validation("ClassGroup.CoordinatorInvalid");
}

/// <summary>Special classes where students wait (task 042). Not in the schedule nor in the occupancy.</summary>
public enum HoldingKind
{
    PendingDistribution,
    Excluded,
    Inactive
}

/// <param name="Weekday">ISO: 1 = Monday ... 7 = Sunday (the only convention of the product).</param>
/// <param name="Start">Wall-clock time of the school, never shifted by a time zone.</param>
public sealed record ClassSchedule(int Weekday, TimeOnly Start, TimeOnly End)
{
    public bool IsValid => Weekday is >= 1 and <= 7 && End > Start;

    public bool Overlaps(ClassSchedule other) => Weekday == other.Weekday && Start < other.End && other.Start < End;
}

/// <summary>A class of a school (task 041): teacher, capacity, weekly schedule and supervising coordinators.</summary>
public sealed class ClassGroup : Entity
{
    public static readonly IReadOnlyDictionary<HoldingKind, string> DefaultHoldingNames = new Dictionary<HoldingKind, string>
    {
        [HoldingKind.PendingDistribution] = "Aguardando distribuição",
        [HoldingKind.Excluded] = "Excluídos",
        [HoldingKind.Inactive] = "Inativos"
    };

    private readonly List<ClassSchedule> _schedules = [];
    private readonly List<Guid> _coordinatorIds = [];

    private ClassGroup() { }

    public Guid TenantId { get; private set; }
    public Guid SchoolId { get; private set; }
    public string Name { get; private set; } = null!;
    public Guid? LevelId { get; private set; }
    public Guid? TeacherId { get; private set; }
    public int? Capacity { get; private set; }
    public string? Location { get; private set; }
    public Guid? AudienceId { get; private set; }
    public bool IsActive { get; private set; }
    public HoldingKind? Holding { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public IReadOnlyList<ClassSchedule> Schedules => _schedules.AsReadOnly();
    public IReadOnlyList<Guid> CoordinatorIds => _coordinatorIds.AsReadOnly();

    public bool IsHolding => Holding is not null;

    public static Result<ClassGroup> Create(Guid tenantId, Guid schoolId, ClassGroupDetails details,
        IReadOnlyList<ClassSchedule> schedules, IReadOnlyList<Guid> coordinatorIds, DateTimeOffset now)
    {
        var group = new ClassGroup
        {
            Id = Guid.CreateVersion7(), TenantId = tenantId, SchoolId = schoolId, IsActive = true, CreatedAt = now,
            UpdatedAt = now
        };
        var applied = group.Apply(details, schedules, coordinatorIds, now);
        return applied.IsSuccess ? Result.Success(group) : Result.Failure<ClassGroup>(applied.Error);
    }

    public static ClassGroup CreateHolding(Guid tenantId, Guid schoolId, HoldingKind kind, DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(), TenantId = tenantId, SchoolId = schoolId, Name = DefaultHoldingNames[kind],
        IsActive = true, Holding = kind, CreatedAt = now, UpdatedAt = now
    };

    public static ClassGroup Restore(Guid id, Guid tenantId, Guid schoolId, string name, Guid? levelId, Guid? teacherId,
        int? capacity, string? location, Guid? audienceId, bool isActive, HoldingKind? holding, DateTimeOffset createdAt,
        DateTimeOffset updatedAt, IEnumerable<ClassSchedule> schedules, IEnumerable<Guid> coordinatorIds)
    {
        var group = new ClassGroup
        {
            Id = id, TenantId = tenantId, SchoolId = schoolId, Name = name, LevelId = levelId, TeacherId = teacherId,
            Capacity = capacity, Location = location, AudienceId = audienceId, IsActive = isActive, Holding = holding,
            CreatedAt = createdAt, UpdatedAt = updatedAt
        };
        group._schedules.AddRange(schedules);
        group._coordinatorIds.AddRange(coordinatorIds);
        return group;
    }

    /// <summary>
    /// Saves the whole form. Coordinators are part of the same save, so editing a class never loses its
    /// coordinator assignments (Azulia FUNC-11).
    /// </summary>
    public Result Update(ClassGroupDetails details, IReadOnlyList<ClassSchedule> schedules,
        IReadOnlyList<Guid> coordinatorIds, DateTimeOffset now)
        => IsHolding ? Result.Failure(ClassGroupErrors.HoldingNotEditable) : Apply(details, schedules, coordinatorIds, now);

    /// <summary>Holding classes only change their display name (task 042: configurable names).</summary>
    public Result RenameHolding(string name, DateTimeOffset now)
    {
        var trimmed = name?.Trim() ?? string.Empty;
        if (trimmed.Length is 0 or > 120) return Result.Failure(ClassGroupErrors.NameInvalid);
        Name = trimmed;
        UpdatedAt = now;
        return Result.Success();
    }

    public Result SetActive(bool active, DateTimeOffset now)
    {
        if (IsHolding) return Result.Failure(ClassGroupErrors.HoldingNotEditable);
        IsActive = active;
        UpdatedAt = now;
        return Result.Success();
    }

    private Result Apply(ClassGroupDetails details, IReadOnlyList<ClassSchedule> schedules,
        IReadOnlyList<Guid> coordinatorIds, DateTimeOffset now)
    {
        var name = details.Name?.Trim() ?? string.Empty;
        if (name.Length is 0 or > 120) return Result.Failure(ClassGroupErrors.NameInvalid);
        if (details.Capacity is < 1 or > 1000) return Result.Failure(ClassGroupErrors.CapacityInvalid);
        var location = string.IsNullOrWhiteSpace(details.Location) ? null : details.Location.Trim();
        if (location is { Length: > 60 }) return Result.Failure(ClassGroupErrors.LocationInvalid);
        if (schedules.Any(s => !s.IsValid)) return Result.Failure(ClassGroupErrors.ScheduleInvalid);
        for (var i = 0; i < schedules.Count; i++)
            for (var j = i + 1; j < schedules.Count; j++)
                if (schedules[i].Overlaps(schedules[j])) return Result.Failure(ClassGroupErrors.ScheduleInvalid);

        Name = name;
        LevelId = details.LevelId;
        TeacherId = details.TeacherId;
        Capacity = details.Capacity;
        Location = location;
        AudienceId = details.AudienceId;
        _schedules.Clear();
        _schedules.AddRange(schedules.OrderBy(s => s.Weekday).ThenBy(s => s.Start));
        _coordinatorIds.Clear();
        _coordinatorIds.AddRange(coordinatorIds.Distinct());
        UpdatedAt = now;
        return Result.Success();
    }
}

public sealed record ClassGroupDetails(
    string Name, Guid? LevelId, Guid? TeacherId, int? Capacity, string? Location, Guid? AudienceId);
