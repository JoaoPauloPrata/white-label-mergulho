using System.Reflection;
using AzuliaWhiteLabel.Api.Tests.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace AzuliaWhiteLabel.Api.Tests.Tenants;

/// <summary>
/// The tenant comes only from the host. No endpoint may take it from the route, query or body,
/// so no handler parameter (or property of a bound parameter) can be named like a tenant. The only exception is the
/// platform console: it runs without a request tenant and its subject is the tenant registry itself.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class EndpointTenantConventionTests(PostgresFixture postgres)
{
    [Fact]
    public async Task No_endpoint_binds_a_tenant_from_the_request()
    {
        await using var factory = new ApiFactory(postgres);
        var endpoints = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>().ToList();

        Assert.NotEmpty(endpoints);

        var offenders = endpoints
            .Where(e => e.Metadata.GetMetadata<AzuliaWhiteLabel.Api.Access.PlatformAdminPolicy>() is null)
            .SelectMany(e => BoundNames(e)
                .Where(name => name.Contains("tenant", StringComparison.OrdinalIgnoreCase))
                .Select(name => $"{e.DisplayName}: {name}"))
            .ToList();

        Assert.True(offenders.Count == 0, $"Endpoints binding a tenant: {string.Join("; ", offenders)}");
    }

    private static IEnumerable<string> BoundNames(RouteEndpoint endpoint)
    {
        foreach (var parameter in endpoint.RoutePattern.Parameters)
            yield return parameter.Name;

        var method = endpoint.Metadata.GetMetadata<MethodInfo>();
        if (method is null) yield break;

        foreach (var parameter in method.GetParameters().Where(p => !IsService(p.ParameterType)))
        {
            yield return parameter.Name ?? string.Empty;

            foreach (var property in parameter.ParameterType.GetProperties(BindingFlags.Public | BindingFlags.Instance))
                yield return $"{parameter.Name}.{property.Name}";
        }
    }

    // Injected services and framework types are not request input.
    private static bool IsService(Type type)
        => type == typeof(CancellationToken)
           || type == typeof(HttpContext)
           || type.IsInterface
           || type.Namespace?.StartsWith("Microsoft.", StringComparison.Ordinal) == true;
}
