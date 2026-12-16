using AzuliaWhiteLabel.Domain.Access;
using AzuliaWhiteLabel.Domain.Common;

namespace AzuliaWhiteLabel.Domain.Members;

/// <summary>
/// A user inside one tenant: whether they administer the whole tenant and their role in each school.
/// </summary>
public sealed class TenantMember
{
    private readonly List<SchoolMembership> _schools = [];

    private TenantMember() { }

    public Guid TenantId { get; private set; }
    public Guid UserId { get; private set; }
    public bool IsTenantAdmin { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public IReadOnlyList<SchoolMembership> Schools => _schools.AsReadOnly();

    public static TenantMember Create(Guid tenantId, Guid userId, DateTimeOffset now) => new()
    {
        TenantId = tenantId,
        UserId = userId,
        CreatedAt = now,
        UpdatedAt = now
    };

    // Persistence only: rebuilds the aggregate from stored state without re-running invariants.
    public static TenantMember Restore(Guid tenantId, Guid userId, bool isTenantAdmin,
        DateTimeOffset createdAt, DateTimeOffset updatedAt, IEnumerable<SchoolMembership> schools)
    {
        var member = new TenantMember
        {
            TenantId = tenantId,
            UserId = userId,
            IsTenantAdmin = isTenantAdmin,
            CreatedAt = createdAt,
            UpdatedAt = updatedAt
        };
        member._schools.AddRange(schools);
        return member;
    }

    /// <summary>Adds a role in a school, or reactivates an inactive membership with the new role.</summary>
    public Result JoinSchool(Guid schoolId, SchoolRole role, bool seesAllClasses, DateTimeOffset now)
    {
        var index = _schools.FindIndex(s => s.SchoolId == schoolId);
        if (index >= 0 && _schools[index].IsActive)
            return Result.Failure(MemberErrors.AlreadyInSchool);

        var membership = new SchoolMembership(schoolId, role, role == SchoolRole.Coordinator && seesAllClasses, true);
        if (index >= 0) _schools[index] = membership;
        else _schools.Add(membership);

        UpdatedAt = now;
        return Result.Success();
    }

    public Result ChangeSchoolRole(Guid schoolId, SchoolRole role, bool seesAllClasses, DateTimeOffset now)
    {
        var index = _schools.FindIndex(s => s.SchoolId == schoolId && s.IsActive);
        if (index < 0)
            return Result.Failure(MemberErrors.NotInSchool);

        _schools[index] = _schools[index] with
        {
            Role = role,
            SeesAllClasses = role == SchoolRole.Coordinator && seesAllClasses
        };
        UpdatedAt = now;
        return Result.Success();
    }

    /// <summary>Removes access to the school, keeping the record (authorship of past data stays valid).</summary>
    public Result LeaveSchool(Guid schoolId, DateTimeOffset now)
    {
        var index = _schools.FindIndex(s => s.SchoolId == schoolId && s.IsActive);
        if (index < 0)
            return Result.Failure(MemberErrors.NotInSchool);

        _schools[index] = _schools[index] with { IsActive = false };
        UpdatedAt = now;
        return Result.Success();
    }

    public void SetTenantAdmin(bool isTenantAdmin, DateTimeOffset now)
    {
        IsTenantAdmin = isTenantAdmin;
        UpdatedAt = now;
    }
}

/// <param name="SeesAllClasses">Coordinator only: supervises every class of the school, not just the assigned ones.</param>
public sealed record SchoolMembership(Guid SchoolId, SchoolRole Role, bool SeesAllClasses, bool IsActive);
