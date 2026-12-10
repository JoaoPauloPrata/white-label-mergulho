using AzuliaWhiteLabel.Application.Common.Interfaces;
using Microsoft.AspNetCore.Authorization;

namespace AzuliaWhiteLabel.Api.Auth;

/// <summary>The authenticated user belongs to the tenant resolved from the request host.</summary>
internal sealed class TenantMemberRequirement : IAuthorizationRequirement;

internal sealed class TenantMemberHandler(
    ITenantContext tenantContext, ICurrentUser currentUser, ITenantMembership membership)
    : AuthorizationHandler<TenantMemberRequirement>
{
    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context, TenantMemberRequirement requirement)
    {
        // Fail closed: no tenant (endpoint opted out of resolution) means no tenant to be a member of.
        if (!currentUser.IsAuthenticated || !tenantContext.HasTenant)
            return;

        var ct = (context.Resource as HttpContext)?.RequestAborted ?? CancellationToken.None;
        if (await membership.IsMemberAsync(tenantContext.TenantId, currentUser.UserId, ct))
            context.Succeed(requirement);
        else
            context.Fail(new AuthorizationFailureReason(this, AuthErrorsReason.NotTenantMember));
    }
}

internal static class AuthErrorsReason
{
    public const string NotTenantMember = "NotTenantMember";
}
