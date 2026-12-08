namespace AzuliaWhiteLabel.Application.Common.Interfaces;

/// <summary>
/// Tenant of the current request, resolved by the API from the host. Repositories and queries over
/// tenant tables take it in the constructor and filter every statement by <see cref="TenantId"/>.
/// Never filter by a tenant id that came from the request body.
/// </summary>
public interface ITenantContext
{
    bool HasTenant { get; }

    /// <summary>Throws when the request has no resolved tenant.</summary>
    Guid TenantId { get; }
}
