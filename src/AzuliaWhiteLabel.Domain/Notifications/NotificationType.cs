namespace AzuliaWhiteLabel.Domain.Notifications;

/// <summary>
/// Catalog of notification types (task 110). The camelCase name is stored in <c>notifications.type</c> and is the key
/// of the school preferences (task 030). New modules add their types here.
/// </summary>
public enum NotificationType
{
    MemberJoined,
    StudentCreated,
    EvaluationSubmitted,
    EvaluationApproved,
    EvaluationRejected,
    LevelPromotionPending,
    LevelPromoted,
    EvaluationPeriodStarting,
    EvaluationPeriodEnding,
    ConsecutiveAbsences,
    LowAttendance,
    StudentsAwaitingAllocation,
    EvaluationsMissing,
    WallPost,
    WallLike,
    WallComment,
    CertificationModulePublished,
    CertificationModuleCompleted,
    CertificateIssued,
    RenewalDue,
    StudentsImported
}
