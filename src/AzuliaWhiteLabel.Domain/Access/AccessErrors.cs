using AzuliaWhiteLabel.Domain.Common;

namespace AzuliaWhiteLabel.Domain.Access;

public static class AccessErrors
{
    /// <summary>The endpoint works on a school and the request did not say which one.</summary>
    public static readonly Error SchoolRequired = Error.Validation("Access.SchoolRequired");

    /// <summary>The user has no active membership in the requested school (or it is not of this tenant).</summary>
    public static readonly Error SchoolForbidden = Error.Forbidden("Access.SchoolForbidden");

    /// <summary>The requested school is paused.</summary>
    public static readonly Error SchoolPaused = Error.Forbidden("Access.SchoolPaused");

    /// <summary>The role of the user in the school does not allow the action.</summary>
    public static readonly Error PermissionDenied = Error.Forbidden("Access.PermissionDenied");

    /// <summary>The action is reserved to the tenant administrators.</summary>
    public static readonly Error TenantAdminRequired = Error.Forbidden("Access.TenantAdminRequired");

    /// <summary>The action is reserved to the platform administrators.</summary>
    public static readonly Error PlatformAdminRequired = Error.Forbidden("Access.PlatformAdminRequired");

    /// <summary>The account must change its password before anything else (task 023).</summary>
    public static readonly Error PasswordChangeRequired = Error.Forbidden("Access.PasswordChangeRequired");

    /// <summary>The row exists but is outside the scope of the user (e.g. a class of another teacher).</summary>
    public static readonly Error OutOfScope = Error.Forbidden("Access.OutOfScope");
}
