using AzuliaWhiteLabel.Domain.Classes;

namespace AzuliaWhiteLabel.Application.Classes;

/// <summary>Write side of <see cref="ClassGroup"/> (with schedules and coordinators) in the request tenant.</summary>
public interface IClassGroupRepository
{
    Task<ClassGroup?> GetAsync(Guid id, CancellationToken ct);
    Task<ClassGroup?> GetHoldingAsync(Guid schoolId, HoldingKind kind, CancellationToken ct);
    Task AddAsync(ClassGroup group, CancellationToken ct);
    Task UpdateAsync(ClassGroup group, CancellationToken ct);
}

/// <summary>
/// Who sees which classes. Teachers see the classes they teach; coordinators the ones they supervise (or all,
/// with "sees all classes"); managers and admins all of the school. The same rule filters students.
/// </summary>
public interface IClassVisibility
{
    Task<bool> CanSeeAsync(Guid classGroupId, CancellationToken ct);
}

public interface IClassQueries
{
    /// <summary>Classes of the active school visible to the current user, with occupancy.</summary>
    Task<IReadOnlyList<ClassGroupListItemDto>> ListAsync(bool includeInactive, CancellationToken ct);

    Task<ClassGroupDto?> GetAsync(Guid id, CancellationToken ct);

    /// <summary>Active members of the active school that may teach or coordinate (for the class form).</summary>
    Task<IReadOnlyList<StaffOptionDto>> StaffAsync(CancellationToken ct);
}

/// <param name="Holding">camelCase holding kind, null for a regular class.</param>
/// <param name="ActiveEnrollments">Students enrolled now (occupancy = this / capacity).</param>
public sealed record ClassGroupListItemDto(
    Guid Id, string Name, string? LevelName, Guid? LevelId, string? TeacherName, Guid? TeacherId, int? Capacity,
    string? Location, Guid? AudienceId, bool IsActive, string? Holding, int ActiveEnrollments,
    bool HasSpecialAttention, IReadOnlyList<ScheduleDto> Schedules);

public sealed record ScheduleDto(int Weekday, TimeOnly Start, TimeOnly End);

public sealed record ClassGroupDto(
    Guid Id, string Name, Guid? LevelId, Guid? TeacherId, int? Capacity, string? Location, Guid? AudienceId,
    bool IsActive, string? Holding, IReadOnlyList<ScheduleDto> Schedules, IReadOnlyList<Guid> CoordinatorIds);

/// <param name="Role">camelCase school role.</param>
public sealed record StaffOptionDto(Guid UserId, string FullName, string Role);
