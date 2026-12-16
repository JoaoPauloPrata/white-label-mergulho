using AzuliaWhiteLabel.Application.Branding;

namespace AzuliaWhiteLabel.Application.Tenants.Queries.GetCurrentTenant;

/// <summary>The tenant of the request host with its public branding (sent before login).</summary>
public sealed record CurrentTenantDto(string Slug, string Name, BrandingDto Branding);

/// <summary>Row of <see cref="ITenantQueries"/>; the branding is added by the handler.</summary>
public sealed record TenantSummaryDto(string Slug, string Name);
