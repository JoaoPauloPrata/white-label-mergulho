using AzuliaWhiteLabel.Application.Common.Interfaces;
using AzuliaWhiteLabel.Application.Platform;

namespace AzuliaWhiteLabel.Api.Tenancy;

/// <summary>Tenant of the current request, set once by <see cref="TenantResolutionMiddleware"/>.</summary>
internal sealed class RequestTenantContext : ITenantContext, ITenantContextSetter
{
    /// <summary>Platform commands only: works inside a tenant on a request that had none.</summary>
    public void Use(Guid tenantId) => Set(tenantId);

    private Guid? _tenantId;

    public bool HasTenant => _tenantId is not null;

    public Guid TenantId => _tenantId
        ?? throw new InvalidOperationException(
            "No tenant resolved for this request. Endpoints marked AllowWithoutTenant must not use tenant data.");

    public void Set(Guid tenantId)
    {
        if (_tenantId is not null)
            throw new InvalidOperationException("The request tenant is already set.");

        _tenantId = tenantId;
    }
}
