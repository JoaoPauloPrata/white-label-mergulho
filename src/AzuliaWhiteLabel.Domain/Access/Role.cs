namespace AzuliaWhiteLabel.Domain.Access;

/// <summary>
/// Effective role of a user in a school. Platform and tenant admins hold no school membership: they act
/// on every school they can reach (all tenants, or every school of one tenant).
/// </summary>
public enum Role
{
    PlatformAdmin,
    TenantAdmin,
    Manager,
    Coordinator,
    Teacher,
    Licensee
}

/// <summary>Roles stored per school membership (<c>school_members.role</c>).</summary>
public enum SchoolRole
{
    Manager,
    Coordinator,
    Teacher,
    Licensee
}

public static class SchoolRoleExtensions
{
    public static Role ToRole(this SchoolRole role) => role switch
    {
        SchoolRole.Manager => Role.Manager,
        SchoolRole.Coordinator => Role.Coordinator,
        SchoolRole.Teacher => Role.Teacher,
        SchoolRole.Licensee => Role.Licensee,
        _ => throw new ArgumentOutOfRangeException(nameof(role), role, null)
    };
}
