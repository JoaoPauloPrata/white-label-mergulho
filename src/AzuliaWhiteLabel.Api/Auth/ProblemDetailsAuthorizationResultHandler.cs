using AzuliaWhiteLabel.Api.Http;
using AzuliaWhiteLabel.Domain.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;

namespace AzuliaWhiteLabel.Api.Auth;

/// <summary>401 and 403 as ProblemDetails with a catalog code, like every other API error.</summary>
internal sealed class ProblemDetailsAuthorizationResultHandler : IAuthorizationMiddlewareResultHandler
{
    private readonly AuthorizationMiddlewareResultHandler _default = new();

    public async Task HandleAsync(
        RequestDelegate next, HttpContext context, AuthorizationPolicy policy, PolicyAuthorizationResult result)
    {
        if (result.Challenged)
        {
            await new ErrorHttpResult(AuthErrors.Unauthenticated).ExecuteAsync(context);
            return;
        }

        if (result.Forbidden)
        {
            var notMember = result.AuthorizationFailure?.FailureReasons
                .Any(r => r.Message == AuthErrorsReason.NotTenantMember) == true;

            if (notMember)
            {
                await new ErrorHttpResult(AuthErrors.NotTenantMember).ExecuteAsync(context);
                return;
            }
        }

        await _default.HandleAsync(next, context, policy, result);
    }
}
