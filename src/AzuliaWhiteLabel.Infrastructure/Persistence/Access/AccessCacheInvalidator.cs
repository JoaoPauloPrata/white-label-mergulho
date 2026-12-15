using AzuliaWhiteLabel.Application.Common.Interfaces;
using AzuliaWhiteLabel.Infrastructure.Persistence.Tenants;

namespace AzuliaWhiteLabel.Infrastructure.Persistence.Access;

/// <summary>
/// Clears the in-process membership cache. With more than one API instance, the others still catch up within
/// the cache TTL (30 s); the per-request access (school, role, paused) is never cached.
/// </summary>
internal sealed class AccessCacheInvalidator(TenantMembershipCache membership) : IAccessCacheInvalidator
{
    public void Invalidate() => membership.Entries.Clear();
}
