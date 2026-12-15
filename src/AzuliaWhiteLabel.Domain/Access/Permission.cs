namespace AzuliaWhiteLabel.Domain.Access;

/// <summary>
/// What a role may do inside a school. The matrix lives only in <see cref="RolePermissions"/>; the API enforces
/// it and the frontend receives it (to hide what the API would refuse). Row-level scope (a teacher sees only
/// the own classes) is applied by the queries on top of these permissions.
/// </summary>
public enum Permission
{
    ViewDashboard,
    ViewStudents,
    ManageStudents,
    ViewStudentPrivateData,
    ViewClasses,
    ManageClasses,
    ViewSchedule,
    TakeAttendance,
    ViewEvaluations,
    EvaluateStudents,
    ApproveEvaluations,
    ViewLibrary,
    ManageLibrary,
    ViewCertification,
    ViewFamilyContent,
    ManageFamilyContent,
    ViewTeam,
    ManageTeam,
    ViewWall,
    PublishPosts,
    ManageSchoolSettings,
    ManageIntegrations,
    ViewReports
}
