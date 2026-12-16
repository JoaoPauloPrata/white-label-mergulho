using AzuliaWhiteLabel.Api.Http;
using AzuliaWhiteLabel.Application.Access;
using AzuliaWhiteLabel.Application.Common.Interfaces;
using AzuliaWhiteLabel.Domain.Access;
using AzuliaWhiteLabel.Domain.Common;

namespace AzuliaWhiteLabel.Api.Access;

/// <summary>
/// Enforces the endpoint's <see cref="AccessPolicy"/> after authentication and tenant membership: role,
/// school membership, paused school and permission are checked on every request, from the database, never
/// from what the client claims. The frontend hides the same actions, but this is the boundary.
/// </summary>
internal sealed class AccessMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(
        HttpContext context, ICurrentUser currentUser, IAccessQueries accessQueries, RequestSchoolScope schoolScope)
    {
        var policy = context.GetEndpoint()?.Metadata.GetMetadata<AccessPolicy>();
        if (policy is null || !currentUser.IsAuthenticated)
        {
            // Anonymous endpoints, or the authorization middleware already refused the request.
            await next(context);
            return;
        }

        // Platform endpoints have no tenant: the check does not go through the tenant access at all.
        if (policy is PlatformAdminPolicy)
        {
            var platformAdmins = context.RequestServices.GetRequiredService<AzuliaWhiteLabel.Application.Platform.IPlatformAdmins>();
            if (await platformAdmins.IsPlatformAdminAsync(currentUser.UserId, context.RequestAborted))
                await next(context);
            else
                await new ErrorHttpResult(AccessErrors.PlatformAdminRequired).ExecuteAsync(context);
            return;
        }

        var access = await accessQueries.GetUserAccessAsync(currentUser.UserId, context.RequestAborted);

        if (access.MustChangePassword
            && context.GetEndpoint()!.Metadata.GetMetadata<AllowWhilePasswordChangePendingMetadata>() is null)
        {
            await new ErrorHttpResult(AccessErrors.PasswordChangeRequired).ExecuteAsync(context);
            return;
        }

        var error = policy switch
        {
            MemberPolicy => null,
            TenantAdminPolicy => access.IsAdmin ? null : AccessErrors.TenantAdminRequired,
            SchoolPolicy school => CheckSchool(context, access, school, schoolScope),
            _ => throw new InvalidOperationException($"Unknown access policy {policy.GetType().Name}.")
        };

        if (error is not null)
        {
            await new ErrorHttpResult(error).ExecuteAsync(context);
            return;
        }

        await next(context);
    }

    private static Error? CheckSchool(
        HttpContext context, UserAccess access, SchoolPolicy policy, RequestSchoolScope schoolScope)
    {
        if (!Guid.TryParse(context.Request.Headers[AccessPolicyExtensions.SchoolHeader], out var schoolId))
            return AccessErrors.SchoolRequired;

        // Unknown id, school of another tenant and school without an active membership look the same.
        var school = access.ForSchool(schoolId);
        if (school is null)
            return AccessErrors.SchoolForbidden;

        // Platform admins still enter a paused school (to inspect and resume it).
        if (!school.IsActive && !access.IsPlatformAdmin)
            return AccessErrors.SchoolPaused;

        if (policy.Permission is { } permission && !RolePermissions.Has(school.Role, permission))
            return AccessErrors.PermissionDenied;

        schoolScope.Set(school);
        return null;
    }
}
