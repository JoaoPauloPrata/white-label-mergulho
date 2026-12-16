using AzuliaWhiteLabel.Domain.Common;

namespace AzuliaWhiteLabel.Domain.Students;

public static class StudentErrors
{
    public static readonly Error NameInvalid = Error.Validation("Student.NameInvalid");
    public static readonly Error GuardianNameInvalid = Error.Validation("Student.GuardianNameInvalid");
    public static readonly Error BirthDateInvalid = Error.Validation("Student.BirthDateInvalid");
    public static readonly Error NotFound = Error.NotFound("Student.NotFound");
    public static readonly Error AlreadyEnrolled = Error.Conflict("Student.AlreadyEnrolled");
    public static readonly Error NotEnrolled = Error.NotFound("Student.NotEnrolled");
    public static readonly Error LevelRequired = Error.Validation("Student.LevelRequired");
    public static readonly Error ClassFull = Error.BusinessRule("Student.ClassFull");
}

public enum Gender
{
    Female,
    Male,
    Other
}

/// <summary>Guardian contact. Name is required; phone and e-mail are optional. Hidden from teachers (SEG-04).</summary>
public sealed record Guardian(string Name, PhoneNumber? Phone, EmailAddress? Email);

/// <summary>A student of a school (task 043).</summary>
public sealed class Student : Entity
{
    private Student() { }

    public Guid TenantId { get; private set; }
    public Guid SchoolId { get; private set; }
    public string FullName { get; private set; } = null!;
    public DateOnly? BirthDate { get; private set; }
    public Gender? Gender { get; private set; }
    public Guid? LevelId { get; private set; }
    public Guardian Guardian { get; private set; } = null!;

    /// <summary>Needs closer attention in class (task 048; "Speck" seal of the Azulia).</summary>
    public bool SpecialAttention { get; private set; }

    /// <summary>Key of the student in an external system (ERP integrations, task 121).</summary>
    public string? ExternalId { get; private set; }

    public bool IsActive { get; private set; }
    public DateTimeOffset? InactiveSince { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public static Result<Student> Create(Guid tenantId, Guid schoolId, StudentData data, DateTimeOffset now)
    {
        var student = new Student
        {
            Id = Guid.CreateVersion7(), TenantId = tenantId, SchoolId = schoolId, IsActive = true, CreatedAt = now,
            UpdatedAt = now
        };
        var applied = student.Update(data, now);
        return applied.IsSuccess ? Result.Success(student) : Result.Failure<Student>(applied.Error);
    }

    public static Student Restore(Guid id, Guid tenantId, Guid schoolId, string fullName, DateOnly? birthDate, Gender? gender,
        Guid? levelId, Guardian guardian, bool specialAttention, string? externalId, bool isActive,
        DateTimeOffset? inactiveSince, DateTimeOffset createdAt, DateTimeOffset updatedAt) => new()
    {
        Id = id, TenantId = tenantId, SchoolId = schoolId, FullName = fullName, BirthDate = birthDate, Gender = gender,
        LevelId = levelId, Guardian = guardian, SpecialAttention = specialAttention, ExternalId = externalId,
        IsActive = isActive, InactiveSince = inactiveSince, CreatedAt = createdAt, UpdatedAt = updatedAt
    };

    public Result Update(StudentData data, DateTimeOffset now)
    {
        var name = Normalize(data.FullName);
        if (name is null) return Result.Failure(StudentErrors.NameInvalid);
        var guardianName = Normalize(data.Guardian.Name);
        if (guardianName is null) return Result.Failure(StudentErrors.GuardianNameInvalid);
        if (data.BirthDate is { } birth && (birth > DateOnly.FromDateTime(now.UtcDateTime) || birth.Year < 1900))
            return Result.Failure(StudentErrors.BirthDateInvalid);

        FullName = name;
        BirthDate = data.BirthDate;
        Gender = data.Gender;
        LevelId = data.LevelId;
        Guardian = data.Guardian with { Name = guardianName };
        SpecialAttention = data.SpecialAttention;
        UpdatedAt = now;
        return Result.Success();
    }

    public void SetLevel(Guid? levelId, DateTimeOffset now)
    {
        LevelId = levelId;
        UpdatedAt = now;
    }

    public void SetExternalId(string? externalId, DateTimeOffset now)
    {
        ExternalId = string.IsNullOrWhiteSpace(externalId) ? null : externalId.Trim();
        UpdatedAt = now;
    }

    /// <summary>Marks the start of the inactivity (base of the automatic cleanup, task 052).</summary>
    public void Deactivate(DateTimeOffset now)
    {
        if (!IsActive) return;
        IsActive = false;
        InactiveSince = now;
        UpdatedAt = now;
    }

    public void Reactivate(DateTimeOffset now)
    {
        if (IsActive) return;
        IsActive = true;
        InactiveSince = null;
        UpdatedAt = now;
    }

    private static string? Normalize(string? value)
    {
        var name = string.Join(' ', (value ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return name.Length is 0 or > 200 ? null : name;
    }
}

public sealed record StudentData(
    string FullName, DateOnly? BirthDate, Gender? Gender, Guid? LevelId, Guardian Guardian, bool SpecialAttention);

public enum EnrollmentStatus
{
    Active,
    Ended
}

/// <summary>Student in a class over a time span. Ended enrollments are the class history of the student.</summary>
public sealed class Enrollment : Entity
{
    private Enrollment() { }

    public Guid TenantId { get; private set; }
    public Guid SchoolId { get; private set; }
    public Guid StudentId { get; private set; }
    public Guid ClassGroupId { get; private set; }
    public EnrollmentStatus Status { get; private set; }
    public DateTimeOffset StartedAt { get; private set; }
    public DateTimeOffset? EndedAt { get; private set; }

    /// <summary>Date the enrollment must be renewed (task 047).</summary>
    public DateOnly? RenewalDate { get; private set; }

    public static Enrollment Start(Guid tenantId, Guid schoolId, Guid studentId, Guid classGroupId, DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(), TenantId = tenantId, SchoolId = schoolId, StudentId = studentId,
        ClassGroupId = classGroupId, Status = EnrollmentStatus.Active, StartedAt = now
    };

    public static Enrollment Restore(Guid id, Guid tenantId, Guid schoolId, Guid studentId, Guid classGroupId,
        EnrollmentStatus status, DateTimeOffset startedAt, DateTimeOffset? endedAt, DateOnly? renewalDate) => new()
    {
        Id = id, TenantId = tenantId, SchoolId = schoolId, StudentId = studentId, ClassGroupId = classGroupId,
        Status = status, StartedAt = startedAt, EndedAt = endedAt, RenewalDate = renewalDate
    };

    public bool IsActive => Status == EnrollmentStatus.Active;

    public void End(DateTimeOffset now)
    {
        if (!IsActive) return;
        Status = EnrollmentStatus.Ended;
        EndedAt = now;
    }

    public void SetRenewalDate(DateOnly? date) => RenewalDate = date;
}
