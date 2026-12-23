using AzuliaWhiteLabel.Domain.Common;

namespace AzuliaWhiteLabel.Domain.Branding;

public enum BrandAsset
{
    Logo,
    Favicon,
    LoginImage
}

public static class BrandAssetLimits
{
    /// <summary>Largest file accepted for an asset: the login image is a full photo, the others are small marks.</summary>
    public static long MaxBytes(BrandAsset asset) => asset == BrandAsset.LoginImage ? 5 * 1024 * 1024 : 2 * 1024 * 1024;
}

/// <summary>
/// The brand contract of a tenant (guide 08 §3): everything that varies between clients, as validated data.
/// Unset fields fall back to the neutral default theme. Derived colors (text over primary/accent) are computed
/// and stored on save, so what was validated is exactly what the browser receives.
/// </summary>
public sealed class TenantBranding
{
    /// <summary>WCAG AA for normal text.</summary>
    public const double MinimumTextContrast = 4.5;

    /// <summary>
    /// WCAG 1.4.11 for UI components: the primary color draws buttons, links and focus rings on the (white)
    /// page background. Text over the primary always reaches AA with black or white, so this is the rule that
    /// actually refuses colors (e.g. a light yellow).
    /// </summary>
    public const double MinimumPrimaryOnBackground = 3.0;

    /// <summary>Background of the neutral sidebar (globals.css <c>--sidebar</c>), used when only the text color is set.</summary>
    public static readonly HexColor DefaultSidebarBackground = HexColor.Restore("#fafafa");

    private readonly Dictionary<ModuleKey, string> _moduleLabels = [];
    private readonly Dictionary<TermKey, Term> _terms = [];
    private readonly Dictionary<BrandAsset, string> _assets = [];

    private TenantBranding() { }

    public Guid TenantId { get; private set; }

    /// <summary>How the client calls the platform. Null: the tenant name.</summary>
    public string? ProductName { get; private set; }

    public HexColor? PrimaryColor { get; private set; }
    public HexColor? PrimaryForeground { get; private set; }
    public HexColor? AccentColor { get; private set; }
    public HexColor? AccentForeground { get; private set; }
    public RadiusPreset Radius { get; private set; } = RadiusPreset.Medium;
    public string Font { get; private set; } = BrandingCatalog.AllowedFonts[0];

    /// <summary>Sidebar background. Null: the neutral default.</summary>
    public HexColor? SidebarColor { get; private set; }

    /// <summary>Sidebar text color chosen by the tenant. Null: derived from the background.</summary>
    public HexColor? SidebarForeground { get; private set; }

    /// <summary>The text color the sidebar uses: the chosen one, or white/black over the chosen background.</summary>
    public HexColor? EffectiveSidebarForeground
        => SidebarForeground ?? (SidebarColor is null ? null : ReadableTextOn(SidebarColor));

    /// <summary>Incremented on every change; caches key on it.</summary>
    public int Version { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>Overrides only; missing keys use <see cref="BrandingCatalog.DefaultModuleLabels"/>.</summary>
    public IReadOnlyDictionary<ModuleKey, string> ModuleLabels => _moduleLabels;

    /// <summary>Overrides only; missing keys use <see cref="BrandingCatalog.DefaultTerms"/>.</summary>
    public IReadOnlyDictionary<TermKey, Term> Terms => _terms;

    /// <summary>Storage paths (never URLs) of the uploaded files.</summary>
    public IReadOnlyDictionary<BrandAsset, string> Assets => _assets;

    public static TenantBranding CreateDefault(Guid tenantId, DateTimeOffset now) => new()
    {
        TenantId = tenantId,
        Version = 1,
        UpdatedAt = now
    };

    // Persistence only: rebuilds the aggregate from stored state without re-running invariants.
    public static TenantBranding Restore(Guid tenantId, string? productName, HexColor? primary, HexColor? primaryForeground,
        HexColor? accent, HexColor? accentForeground, RadiusPreset radius, string font, HexColor? sidebar,
        HexColor? sidebarForeground, int version, DateTimeOffset updatedAt,
        IReadOnlyDictionary<ModuleKey, string> moduleLabels, IReadOnlyDictionary<TermKey, Term> terms,
        IReadOnlyDictionary<BrandAsset, string> assets)
    {
        var branding = new TenantBranding
        {
            TenantId = tenantId,
            ProductName = productName,
            PrimaryColor = primary,
            PrimaryForeground = primaryForeground,
            AccentColor = accent,
            AccentForeground = accentForeground,
            Radius = radius,
            Font = font,
            SidebarColor = sidebar,
            SidebarForeground = sidebarForeground,
            Version = version,
            UpdatedAt = updatedAt
        };
        foreach (var (key, value) in moduleLabels) branding._moduleLabels[key] = value;
        foreach (var (key, value) in terms) branding._terms[key] = value;
        foreach (var (key, value) in assets) branding._assets[key] = value;
        return branding;
    }

    /// <summary>Visual identity: name, colors, radius and font. Null colors go back to the default theme.</summary>
    public Result UpdateIdentity(string? productName, HexColor? primary, HexColor? accent, RadiusPreset radius,
        string? font, DateTimeOffset now)
    {
        var name = string.IsNullOrWhiteSpace(productName) ? null : productName.Trim();
        if (name is { Length: > BrandingCatalog.MaxProductNameLength } || (name is not null && HasMarkup(name)))
            return Result.Failure(BrandingErrors.ProductNameInvalid);

        var primaryForeground = primary is null ? null : ReadableTextOn(primary);
        if (primary is not null && (primaryForeground is null || primary.ContrastWith(HexColor.White) < MinimumPrimaryOnBackground))
            return Result.Failure(BrandingErrors.PrimaryContrastTooLow);

        var accentForeground = accent is null ? null : ReadableTextOn(accent);
        if (accent is not null && accentForeground is null)
            return Result.Failure(BrandingErrors.AccentContrastTooLow);

        var chosenFont = string.IsNullOrWhiteSpace(font) ? BrandingCatalog.AllowedFonts[0] : font.Trim();
        if (!BrandingCatalog.AllowedFonts.Contains(chosenFont))
            return Result.Failure(BrandingErrors.FontNotAllowed);

        ProductName = name;
        PrimaryColor = primary;
        PrimaryForeground = primaryForeground;
        AccentColor = accent;
        AccentForeground = accentForeground;
        Radius = radius;
        Font = chosenFont;
        Touch(now);
        return Result.Success();
    }

    /// <summary>
    /// Sidebar colors. The text must reach AA over the background (the chosen one or the neutral default); without
    /// a chosen text color, white or black is picked over the background.
    /// </summary>
    public Result UpdateSidebar(HexColor? background, HexColor? foreground, DateTimeOffset now)
    {
        var text = foreground ?? (background is null ? null : ReadableTextOn(background));
        if (background is not null && text is null)
            return Result.Failure(BrandingErrors.SidebarContrastTooLow);
        if (text is not null && text.ContrastWith(background ?? DefaultSidebarBackground) < MinimumTextContrast)
            return Result.Failure(BrandingErrors.SidebarContrastTooLow);

        SidebarColor = background;
        SidebarForeground = foreground;
        Touch(now);
        return Result.Success();
    }

    /// <summary>Replaces the module label overrides. Blank labels are dropped (back to the default).</summary>
    public Result SetModuleLabels(IReadOnlyDictionary<ModuleKey, string?> labels, DateTimeOffset now)
    {
        var cleaned = new Dictionary<ModuleKey, string>();
        foreach (var (key, raw) in labels)
        {
            if (string.IsNullOrWhiteSpace(raw)) continue;
            var label = raw.Trim();
            if (label.Length > BrandingCatalog.MaxLabelLength || HasMarkup(label))
                return Result.Failure(BrandingErrors.ModuleLabelInvalid);
            if (label != BrandingCatalog.DefaultModuleLabels[key])
                cleaned[key] = label;
        }

        _moduleLabels.Clear();
        foreach (var (key, label) in cleaned) _moduleLabels[key] = label;
        Touch(now);
        return Result.Success();
    }

    /// <summary>Replaces the vocabulary overrides. A term with a blank singular is dropped (back to the default).</summary>
    public Result SetTerms(IReadOnlyDictionary<TermKey, Term?> terms, DateTimeOffset now)
    {
        var cleaned = new Dictionary<TermKey, Term>();
        foreach (var (key, raw) in terms)
        {
            if (raw is null || string.IsNullOrWhiteSpace(raw.Singular)) continue;
            var singular = raw.Singular.Trim();
            var plural = string.IsNullOrWhiteSpace(raw.Plural) ? null : raw.Plural.Trim();
            if (plural is null || !IsValidTerm(singular) || !IsValidTerm(plural))
                return Result.Failure(BrandingErrors.TermInvalid);

            var term = new Term(singular, plural, raw.Gender);
            if (term != BrandingCatalog.DefaultTerms[key])
                cleaned[key] = term;
        }

        _terms.Clear();
        foreach (var (key, term) in cleaned) _terms[key] = term;
        Touch(now);
        return Result.Success();
    }

    public void SetAsset(BrandAsset asset, string storagePath, DateTimeOffset now)
    {
        _assets[asset] = storagePath;
        Touch(now);
    }

    /// <summary>Returns the removed storage path, if any.</summary>
    public string? RemoveAsset(BrandAsset asset, DateTimeOffset now)
    {
        if (!_assets.Remove(asset, out var path)) return null;
        Touch(now);
        return path;
    }

    /// <summary>White or black, whichever reaches AA over <paramref name="background"/> (prefers more contrast).</summary>
    public static HexColor? ReadableTextOn(HexColor background)
    {
        var best = background.ContrastWith(HexColor.White) >= background.ContrastWith(HexColor.Black)
            ? HexColor.White
            : HexColor.Black;
        return background.ContrastWith(best) >= MinimumTextContrast ? best : null;
    }

    private static bool IsValidTerm(string value)
        => value.Length is > 0 and <= BrandingCatalog.MaxLabelLength && !HasMarkup(value);

    // Labels and names end up in HTML and in message templates: no markup, no template braces.
    private static bool HasMarkup(string value) => value.IndexOfAny(['<', '>', '{', '}', '|']) >= 0;

    private void Touch(DateTimeOffset now)
    {
        Version++;
        UpdatedAt = now;
    }
}
