using AzuliaWhiteLabel.Application.Branding;
using AzuliaWhiteLabel.Application.Common.Interfaces;
using AzuliaWhiteLabel.Domain.Common;
using AzuliaWhiteLabel.Domain.Tenants;
using Mediator;

namespace AzuliaWhiteLabel.Application.Tenants.Queries.GetCurrentTenant;

internal sealed class GetCurrentTenantHandler(ITenantContext tenantContext, ITenantQueries queries, IBrandingQueries branding)
    : IQueryHandler<GetCurrentTenantQuery, Result<CurrentTenantDto>>
{
    public async ValueTask<Result<CurrentTenantDto>> Handle(GetCurrentTenantQuery query, CancellationToken ct)
    {
        var tenant = await queries.GetByIdAsync(tenantContext.TenantId, ct);
        return tenant is not null
            ? Result.Success(new CurrentTenantDto(tenant.Slug, tenant.Name, tenant.PrimaryHost, await branding.GetAsync(ct)))
            : Result.Failure<CurrentTenantDto>(TenantErrors.NotFound);
    }
}
