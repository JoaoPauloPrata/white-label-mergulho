using AzuliaWhiteLabel.Application.Common.Interfaces;
using AzuliaWhiteLabel.Application.Tenants;

namespace AzuliaWhiteLabel.Application.Branding;

/// <summary>
/// The platform operator's tenant keeps the default theme of the product: every brand change on it is refused,
/// whether it comes from the web interface or from the MCP tools.
/// </summary>
internal static class BrandingLock
{
    public static async Task<bool> IsLockedAsync(ITenantRepository tenants, ITenantContext context, CancellationToken ct)
        => (await tenants.GetByIdAsync(context.TenantId, ct))?.IsPlatformOperator ?? false;
}
