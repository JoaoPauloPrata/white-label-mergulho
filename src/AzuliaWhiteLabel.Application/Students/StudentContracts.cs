using AzuliaWhiteLabel.Domain.Common;
using AzuliaWhiteLabel.Domain.Students;

namespace AzuliaWhiteLabel.Application.Students;

/// <summary>Write side of <see cref="Student"/> in the request tenant.</summary>
public interface IStudentRepository
{
    Task<Student?> GetAsync(Guid id, CancellationToken ct);
    Task AddAsync(Student student, CancellationToken ct);
    Task UpdateAsync(Student student, CancellationToken ct);
}

/// <summary>Write side of <see cref="Enrollment"/> in the request tenant.</summary>
public interface IEnrollmentRepository
{
    Task<IReadOnlyList<Enrollment>> GetActiveAsync(Guid studentId, CancellationToken ct);
    Task<int> CountActiveAsync(Guid classGroupId, CancellationToken ct);

    /// <summary>Fails with <see cref="StudentErrors.AlreadyEnrolled"/> when the student is already active in the class.</summary>
    Task<Result> AddAsync(Enrollment enrollment, CancellationToken ct);

    Task UpdateAsync(Enrollment enrollment, CancellationToken ct);
}

public interface IStudentQueries
{
    /// <summary>Students of the active school visible to the current user (teachers: of the own classes).</summary>
    Task<StudentPageDto> ListAsync(StudentFilter filter, CancellationToken ct);

    /// <summary>Profile of a visible student; guardian data only when <paramref name="withPrivateData"/>.</summary>
    Task<StudentProfileDto?> GetProfileAsync(Guid id, bool withPrivateData, CancellationToken ct);

    /// <summary>Whether the current user sees the student (active enrollment in a visible class, or manager scope).</summary>
    Task<bool> CanSeeAsync(Guid id, CancellationToken ct);
}

/// <param name="Status">"active", "inactive" or null for both.</param>
/// <param name="WithoutLevel">Only students with no level.</param>
public sealed record StudentFilter(
    string? Search, Guid? ClassGroupId, Guid? LevelId, bool WithoutLevel, string? Status, int Page, int PageSize);

public sealed record StudentPageDto(IReadOnlyList<StudentListItemDto> Items, int Total, int Page, int PageSize);

/// <param name="Classes">Active classes of the student (name and holding kind).</param>
public sealed record StudentListItemDto(
    Guid Id, string FullName, DateOnly? BirthDate, Guid? LevelId, string? LevelName, bool IsActive,
    bool SpecialAttention, IReadOnlyList<StudentClassDto> Classes);

/// <param name="Holding">camelCase holding kind, null for a regular class.</param>
/// <param name="RenewalInDays">Days to the re-enrollment date, only inside the school warning window (task 047).</param>
public sealed record StudentClassDto(Guid ClassGroupId, string Name, string? Holding, int? RenewalInDays = null);

/// <param name="Guardian">Null for teachers (SEG-04).</param>
public sealed record StudentProfileDto(
    Guid Id, string FullName, DateOnly? BirthDate, string? Gender, Guid? LevelId, string? LevelName, bool IsActive,
    DateTimeOffset? InactiveSince, bool SpecialAttention, GuardianDto? Guardian, IReadOnlyList<EnrollmentHistoryDto> Enrollments)
{
    /// <summary>When an inactive student will be deleted by the tenant retention (task 052); null = never.</summary>
    public DateTimeOffset? DeletesAt { get; init; }
}

public sealed record GuardianDto(string Name, string? Phone, string? Email);

public sealed record EnrollmentHistoryDto(
    Guid Id, Guid ClassGroupId, string ClassName, string? Holding, bool IsActive, DateTimeOffset StartedAt,
    DateTimeOffset? EndedAt, DateOnly? RenewalDate);
