using AzuliaWhiteLabel.Domain.Access;

namespace AzuliaWhiteLabel.Api.Access;

/// <summary>
/// Access policy of an endpoint, enforced by <see cref="AccessMiddleware"/>. Every endpoint that is not
/// anonymous declares exactly one (a convention test fails otherwise).
/// </summary>
internal abstract record AccessPolicy;

/// <summary>Any authenticated member of the tenant (e.g. the own profile).</summary>
internal sealed record MemberPolicy : AccessPolicy;

/// <summary>Works on the school of the <c>X-School-Id</c> header; the role there must have the permission.</summary>
internal sealed record SchoolPolicy(Permission? Permission) : AccessPolicy;

/// <summary>Tenant administrators (and platform administrators).</summary>
internal sealed record TenantAdminPolicy : AccessPolicy;

/// <summary>Platform administrators only.</summary>
internal sealed record PlatformAdminPolicy : AccessPolicy;

internal static class AccessPolicyExtensions
{
    public const string SchoolHeader = "X-School-Id";

    public static TBuilder RequireMember<TBuilder>(this TBuilder builder) where TBuilder : IEndpointConventionBuilder
        => builder.WithMetadata(new MemberPolicy());

    /// <summary>Any role of the school; <paramref name="permission"/> narrows it down.</summary>
    public static TBuilder RequireSchool<TBuilder>(this TBuilder builder, Permission? permission = null)
        where TBuilder : IEndpointConventionBuilder
        => builder.WithMetadata(new SchoolPolicy(permission));

    public static TBuilder RequireTenantAdmin<TBuilder>(this TBuilder builder) where TBuilder : IEndpointConventionBuilder
        => builder.WithMetadata(new TenantAdminPolicy());

    public static TBuilder RequirePlatformAdmin<TBuilder>(this TBuilder builder) where TBuilder : IEndpointConventionBuilder
        => builder.WithMetadata(new PlatformAdminPolicy());
}
