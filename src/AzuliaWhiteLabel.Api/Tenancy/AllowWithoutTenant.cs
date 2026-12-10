namespace AzuliaWhiteLabel.Api.Tenancy;

/// <summary>
/// Endpoint metadata: the endpoint runs without a resolved tenant (health, OpenAPI, diagnostics).
/// Every other endpoint requires one; that is the safe default.
/// </summary>
internal sealed class AllowWithoutTenantMetadata
{
    public static readonly AllowWithoutTenantMetadata Instance = new();
}

internal static class AllowWithoutTenantExtensions
{
    public static TBuilder AllowWithoutTenant<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder
        => builder.WithMetadata(AllowWithoutTenantMetadata.Instance);
}
