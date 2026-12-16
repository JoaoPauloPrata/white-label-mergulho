using AzuliaWhiteLabel.Domain.Branding;

namespace AzuliaWhiteLabel.Application.Branding;

/// <summary>Write side of <see cref="TenantBranding"/> for the request tenant.</summary>
public interface ITenantBrandingRepository
{
    /// <summary>The stored branding, or the default one when the tenant never saved any.</summary>
    Task<TenantBranding> GetAsync(CancellationToken ct);

    /// <summary>Insert or update.</summary>
    Task SaveAsync(TenantBranding branding, CancellationToken ct);
}

/// <summary>Read side: the branding of the request tenant as sent to every page (cached per tenant).</summary>
public interface IBrandingQueries
{
    Task<BrandingDto> GetAsync(CancellationToken ct);

    /// <summary>Terms of the request tenant (defaults when the request has no tenant).</summary>
    Task<Vocabulary> GetVocabularyAsync(CancellationToken ct);

    /// <summary>Drops the cached branding of the request tenant after a change.</summary>
    void Invalidate();
}

/// <param name="ProductName">Product name chosen by the tenant, or the tenant name.</param>
/// <param name="Theme">Validated values only; the frontend turns them into CSS variables.</param>
/// <param name="Assets">Same-origin URLs (with the version, for caching), null when not uploaded.</param>
/// <param name="ModuleLabels">Every module key with the label to show (default or override).</param>
/// <param name="Terms">Every term key with the configured term (default or override).</param>
/// <param name="Overrides">What the tenant changed, for the edit screen.</param>
public sealed record BrandingDto(
    string ProductName,
    int Version,
    ThemeDto Theme,
    BrandAssetsDto Assets,
    IReadOnlyDictionary<string, string> ModuleLabels,
    IReadOnlyDictionary<string, TermDto> Terms,
    BrandingOverridesDto Overrides);

/// <param name="SidebarForeground">Text color the sidebar uses (chosen or derived from <paramref name="Sidebar"/>).</param>
public sealed record ThemeDto(
    string? Primary, string? PrimaryForeground, string? Accent, string? AccentForeground, string Radius, string Font,
    string? Sidebar, string? SidebarForeground);

public sealed record BrandAssetsDto(string? Logo, string? Favicon, string? LoginImage);

/// <param name="Gender">"masculine" or "feminine".</param>
public sealed record TermDto(string Singular, string Plural, string Gender);

/// <param name="SidebarForeground">Sidebar text color chosen by the tenant; null when derived from the background.</param>
public sealed record BrandingOverridesDto(
    string? ProductName,
    string? SidebarForeground,
    IReadOnlyDictionary<string, string> ModuleLabels,
    IReadOnlyDictionary<string, TermDto> Terms,
    IReadOnlyList<string> AllowedFonts,
    IReadOnlyDictionary<string, string> DefaultModuleLabels,
    IReadOnlyDictionary<string, TermDto> DefaultTerms);
