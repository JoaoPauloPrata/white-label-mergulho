namespace AzuliaWhiteLabel.Application.Common.Interfaces;

/// <summary>
/// Whether a user belongs to a tenant (platform admins belong to every tenant). Checked on every authenticated request, so implementations cache
/// briefly: removing a member may take a few seconds to apply.
/// </summary>
public interface ITenantMembership
{
    Task<bool> IsMemberAsync(Guid tenantId, Guid userId, CancellationToken ct);
}
