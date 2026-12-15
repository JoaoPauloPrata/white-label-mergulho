namespace AzuliaWhiteLabel.Domain.Access;

/// <summary>
/// The access matrix (docs/autorizacao.md), based on guide 02 §2. The single place where a role is
/// mapped to what it may do.
/// </summary>
public static class RolePermissions
{
    private static readonly Permission[] Manager =
    [
        Permission.ViewDashboard,
        Permission.ViewStudents, Permission.ManageStudents, Permission.ViewStudentPrivateData,
        Permission.ViewClasses, Permission.ManageClasses,
        Permission.ViewSchedule,
        Permission.ViewEvaluations, Permission.EvaluateStudents, Permission.ApproveEvaluations,
        Permission.ViewLibrary, Permission.ViewCertification,
        Permission.ViewFamilyContent,
        Permission.ViewTeam, Permission.ManageTeam,
        Permission.ViewWall, Permission.PublishPosts,
        Permission.ManageSchoolSettings, Permission.ManageIntegrations,
        Permission.ViewReports
    ];

    private static readonly Permission[] Coordinator =
    [
        Permission.ViewDashboard,
        Permission.ViewStudents, Permission.ManageStudents, Permission.ViewStudentPrivateData,
        Permission.ViewClasses, Permission.ManageClasses,
        Permission.ViewSchedule, Permission.TakeAttendance,
        Permission.ViewEvaluations, Permission.EvaluateStudents, Permission.ApproveEvaluations,
        Permission.ViewLibrary, Permission.ViewCertification,
        Permission.ViewFamilyContent,
        Permission.ViewTeam,
        Permission.ViewWall, Permission.PublishPosts,
        Permission.ViewReports
    ];

    // A teacher reads students and classes (the own ones only), takes attendance and evaluates.
    // Never sees the guardian data (SEG-04).
    private static readonly Permission[] Teacher =
    [
        Permission.ViewDashboard,
        Permission.ViewStudents,
        Permission.ViewClasses,
        Permission.ViewSchedule, Permission.TakeAttendance,
        Permission.ViewEvaluations, Permission.EvaluateStudents,
        Permission.ViewLibrary, Permission.ViewCertification,
        Permission.ViewFamilyContent,
        Permission.ViewTeam,
        Permission.ViewWall
    ];

    // A licensed partner only reaches the family content (task 086).
    private static readonly Permission[] Licensee = [Permission.ViewFamilyContent];

    // Admins do everything except taking attendance, which belongs to who teaches (guide 02 §2).
    // Shared content (library, family content) is managed only here.
    private static readonly Permission[] Admin = Enum.GetValues<Permission>()
        .Where(p => p != Permission.TakeAttendance)
        .ToArray();

    public static IReadOnlyList<Permission> For(Role role) => role switch
    {
        Role.PlatformAdmin => Admin,
        Role.TenantAdmin => Admin,
        Role.Manager => Manager,
        Role.Coordinator => Coordinator,
        Role.Teacher => Teacher,
        Role.Licensee => Licensee,
        _ => throw new ArgumentOutOfRangeException(nameof(role), role, null)
    };

    public static bool Has(Role role, Permission permission) => For(role).Contains(permission);
}
