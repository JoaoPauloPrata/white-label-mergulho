using AzuliaWhiteLabel.Domain.Classes;
using AzuliaWhiteLabel.Domain.Common;

namespace AzuliaWhiteLabel.Domain.Attendance;

public static class AttendanceErrors
{
    /// <summary>The class has no lesson on that weekday and start time.</summary>
    public static readonly Error NoLessonAtThisTime = Error.Validation("Attendance.NoLessonAtThisTime");

    public static readonly Error StudentNotInClass = Error.Validation("Attendance.StudentNotInClass");
    public static readonly Error FutureDate = Error.Validation("Attendance.FutureDate");
    public static readonly Error RangeInvalid = Error.Validation("Attendance.RangeInvalid");
}

public enum AttendanceStatus
{
    Present,
    Absent
}

/// <summary>Where a presence came from. The browser never chooses it: the app records manual ones.</summary>
public enum AttendanceSource
{
    Manual,
    Turnstile
}

public sealed record AttendanceEntry(Guid StudentId, AttendanceStatus Status, AttendanceSource Source);

/// <summary>One lesson of a class (date and start time) with its attendance list (task 061).</summary>
public sealed class ClassSession : Entity
{
    private readonly Dictionary<Guid, AttendanceEntry> _entries = [];

    private ClassSession() { }

    public Guid TenantId { get; private set; }
    public Guid SchoolId { get; private set; }
    public Guid ClassGroupId { get; private set; }
    public DateOnly Date { get; private set; }
    public TimeOnly Start { get; private set; }
    public Guid? TakenBy { get; private set; }
    public DateTimeOffset TakenAt { get; private set; }
    public IReadOnlyCollection<AttendanceEntry> Entries => _entries.Values;

    /// <summary>Opens the session of a lesson that exists in the class schedule.</summary>
    public static Result<ClassSession> Open(ClassGroup group, DateOnly date, TimeOnly start, DateOnly today, DateTimeOffset now)
    {
        if (date > today) return Result.Failure<ClassSession>(AttendanceErrors.FutureDate);
        var weekday = date.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)date.DayOfWeek;
        if (!group.Schedules.Any(s => s.Weekday == weekday && s.Start == start))
            return Result.Failure<ClassSession>(AttendanceErrors.NoLessonAtThisTime);

        return Result.Success(new ClassSession
        {
            Id = Guid.CreateVersion7(), TenantId = group.TenantId, SchoolId = group.SchoolId, ClassGroupId = group.Id,
            Date = date, Start = start, TakenAt = now
        });
    }

    public static ClassSession Restore(Guid id, Guid tenantId, Guid schoolId, Guid classGroupId, DateOnly date, TimeOnly start,
        Guid? takenBy, DateTimeOffset takenAt, IEnumerable<AttendanceEntry> entries)
    {
        var session = new ClassSession
        {
            Id = id, TenantId = tenantId, SchoolId = schoolId, ClassGroupId = classGroupId, Date = date, Start = start,
            TakenBy = takenBy, TakenAt = takenAt
        };
        foreach (var entry in entries) session._entries[entry.StudentId] = entry;
        return session;
    }

    /// <summary>
    /// Records the attendance taken in the app. A presence registered by the turnstile stays a turnstile presence
    /// unless the teacher marks the student absent.
    /// </summary>
    public void TakeManual(Guid takenBy, IReadOnlyDictionary<Guid, AttendanceStatus> statuses, DateTimeOffset now)
    {
        foreach (var (studentId, status) in statuses)
        {
            var keepsTurnstile = status == AttendanceStatus.Present
                && _entries.TryGetValue(studentId, out var current) && current.Source == AttendanceSource.Turnstile;
            _entries[studentId] = new AttendanceEntry(studentId, status,
                keepsTurnstile ? AttendanceSource.Turnstile : AttendanceSource.Manual);
        }

        TakenBy = takenBy;
        TakenAt = now;
    }

    /// <summary>Presence registered by the turnstile integration (task 126).</summary>
    public void RecordTurnstile(Guid studentId, DateTimeOffset now)
    {
        _entries[studentId] = new AttendanceEntry(studentId, AttendanceStatus.Present, AttendanceSource.Turnstile);
        TakenAt = now;
    }
}
