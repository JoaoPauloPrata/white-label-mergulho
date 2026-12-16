using System.Security.Claims;
using System.Text.Encodings.Web;
using AzuliaWhiteLabel.Application.AccessTokens;
using AzuliaWhiteLabel.Domain.AccessTokens;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace AzuliaWhiteLabel.Api.Auth;

/// <summary>
/// Authenticates <c>Authorization: Bearer azwl_...</c> (task 151). The principal looks like a session one
/// (<c>sub</c> = user), plus the tenant the token was issued on: <see cref="TenantMemberHandler"/> refuses the
/// token on any other host. Everything after that (membership, role, school) is checked as for a session.
/// </summary>
internal sealed class PersonalAccessTokenHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder,
    IPersonalAccessTokenAuthenticator tokens, TimeProvider clock)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "PersonalAccessToken";
    public const string TenantClaim = "tenant_id";
    public const string TokenClaim = "token_id";

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var token = BearerValue(Request);
        if (!PersonalAccessToken.LooksLikeToken(token))
            return AuthenticateResult.NoResult();

        var now = clock.GetUtcNow();
        var found = await tokens.FindActiveAsync(PersonalAccessToken.Hash(token!), now, Context.RequestAborted);
        if (found is null)
            return AuthenticateResult.Fail("Invalid, expired or revoked token.");

        await tokens.TouchAsync(found.TokenId, now, Context.RequestAborted);

        var identity = new ClaimsIdentity(
        [
            new Claim("sub", found.UserId.ToString()),
            new Claim(TenantClaim, found.TenantId.ToString()),
            new Claim(TokenClaim, found.TokenId.ToString())
        ], SchemeName);
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName));
    }

    /// <summary>The bearer value of the request, if any.</summary>
    public static string? BearerValue(HttpRequest request)
    {
        var header = request.Headers.Authorization.ToString();
        return header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? header["Bearer ".Length..].Trim() : null;
    }

    /// <summary>Whether the request was authenticated by a personal token (not by a signed-in session).</summary>
    public static bool IsTokenPrincipal(ClaimsPrincipal user) => user.HasClaim(c => c.Type == TokenClaim);
}
