using AzuliaWhiteLabel.Domain.Access;
using AzuliaWhiteLabel.Domain.Schools;

namespace AzuliaWhiteLabel.Application.Access;

/// <summary>
/// What a user can reach in the request tenant. Platform and tenant admins get every school of the tenant
/// with their admin role; other users get one entry per active membership.
/// </summary>
/// <param name="MustChangePassword">The API refuses everything but the password change while set (task 023).</param>
/// <param name="ProfileComplete">CPF, phone and birth date filled (task 024).</param>
public sealed record UserAccess(bool IsPlatformAdmin, bool IsTenantAdmin, IReadOnlyList<SchoolAccess> Schools,
    bool MustChangePassword = false, bool ProfileComplete = false)
{
    public static readonly UserAccess None = new(false, false, []);

    public bool IsAdmin => IsPlatformAdmin || IsTenantAdmin;

    public SchoolAccess? ForSchool(Guid schoolId) => Schools.FirstOrDefault(s => s.SchoolId == schoolId);
}

public sealed record SchoolAccess(
    Guid SchoolId,
    string SchoolName,
    SchoolKind SchoolKind,
    SchoolStatus SchoolStatus,
    Role Role,
    bool SeesAllClasses)
{
    public bool IsActive => SchoolStatus == SchoolStatus.Active;

    /// <summary>Admins and coordinators flagged "sees all classes" are not limited to assigned classes.</summary>
    public bool SeesEveryClass => Role is Role.PlatformAdmin or Role.TenantAdmin or Role.Manager
                                  || (Role == Role.Coordinator && SeesAllClasses);
}
