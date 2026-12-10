using AzuliaWhiteLabel.Api.Http;
using AzuliaWhiteLabel.Application.Tenants;
using AzuliaWhiteLabel.Domain.Tenants;

namespace AzuliaWhiteLabel.Api.Tenancy;

/// <summary>
/// Resolves the tenant from the request host (after forwarded headers from trusted proxies) and fills
/// <see cref="RequestTenantContext"/>. Never from a header, query or body value chosen by the client.
/// Unknown host → 404; suspended tenant → 403.
/// </summary>
internal sealed class TenantResolutionMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, ITenantResolver resolver, RequestTenantContext tenantContext)
    {
        var endpoint = context.GetEndpoint();

        // No endpoint: routing answers 404 by itself. Opted-out endpoints run without a tenant.
        if (endpoint is null || endpoint.Metadata.GetMetadata<AllowWithoutTenantMetadata>() is not null)
        {
            await next(context);
            return;
        }

        var host = HostName.Create(context.Request.Host.Host);
        var tenant = host.IsSuccess ? await resolver.ResolveAsync(host.Value, context.RequestAborted) : null;

        if (tenant is null)
        {
            await new ErrorHttpResult(TenantErrors.NotFound).ExecuteAsync(context);
            return;
        }

        if (tenant.Status == TenantStatus.Suspended)
        {
            await new ErrorHttpResult(TenantErrors.Suspended).ExecuteAsync(context);
            return;
        }

        tenantContext.Set(tenant.Id);
        await next(context);
    }
}
