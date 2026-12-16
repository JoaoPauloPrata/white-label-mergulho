using AzuliaWhiteLabel.Application.Common.Interfaces;
using AzuliaWhiteLabel.Domain.AccessTokens;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;

namespace AzuliaWhiteLabel.Api.Auth;

internal static class AuthenticationSetup
{
    /// <summary>Valid session only, without tenant membership: platform endpoints (no tenant on the request).</summary>
    public const string AuthenticatedOnlyPolicy = "AuthenticatedOnly";

    /// <summary>
    /// Supabase Auth: access tokens are validated with the project's public keys (ES256, discovered from
    /// Auth:Authority). No shared secret lives in the API. Every endpoint requires an authenticated member of
    /// the request tenant unless it is marked AllowAnonymous.
    /// </summary>
    public static IServiceCollection AddSupabaseAuthentication(this IServiceCollection services, IConfiguration configuration)
    {
        var authority = configuration["Auth:Authority"]
            ?? throw new InvalidOperationException("Auth:Authority is not configured (Supabase Auth URL, .../auth/v1).");

        // One bearer header, two kinds of credential: personal tokens (azwl_...) go to their handler, anything else
        // is a Supabase session JWT.
        const string bearerSelector = "SessionOrToken";
        services
            .AddAuthentication(bearerSelector)
            .AddPolicyScheme(bearerSelector, null, options => options.ForwardDefaultSelector = context =>
                PersonalAccessToken.LooksLikeToken(PersonalAccessTokenHandler.BearerValue(context.Request))
                    ? PersonalAccessTokenHandler.SchemeName
                    : JwtBearerDefaults.AuthenticationScheme)
            .AddScheme<AuthenticationSchemeOptions, PersonalAccessTokenHandler>(PersonalAccessTokenHandler.SchemeName, null)
            .AddJwtBearer(options =>
            {
                options.Authority = authority;
                options.Audience = configuration["Auth:Audience"] ?? "authenticated";
                options.MapInboundClaims = false; // keep "sub" and "email" as issued
                options.TokenValidationParameters.ValidIssuer = authority;
                options.TokenValidationParameters.ClockSkew = TimeSpan.FromSeconds(30);
            });

        services.AddAuthorizationBuilder()
            .AddPolicy(AuthenticatedOnlyPolicy, policy => policy.RequireAuthenticatedUser())
            .SetFallbackPolicy(new AuthorizationPolicyBuilder()
                .RequireAuthenticatedUser()
                .AddRequirements(new TenantMemberRequirement())
                .Build());

        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentUser, HttpCurrentUser>();
        services.AddScoped<IAuthorizationHandler, TenantMemberHandler>();
        services.AddSingleton<IAuthorizationMiddlewareResultHandler, ProblemDetailsAuthorizationResultHandler>();

        return services;
    }
}
