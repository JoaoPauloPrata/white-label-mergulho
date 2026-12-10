using System.Security.Claims;
using AzuliaWhiteLabel.Application.Common.Interfaces;

namespace AzuliaWhiteLabel.Api.Auth;

/// <summary>User from the validated Supabase Auth token: <c>sub</c> is the auth user id.</summary>
internal sealed class HttpCurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    private ClaimsPrincipal? Principal => accessor.HttpContext?.User;

    public bool IsAuthenticated => Principal?.Identity?.IsAuthenticated == true;

    public Guid UserId => IsAuthenticated && Guid.TryParse(Principal!.FindFirstValue("sub"), out var id)
        ? id
        : throw new InvalidOperationException("The request has no authenticated user.");

    public string? Email => Principal?.FindFirstValue("email");
}
