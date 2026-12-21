using AzuliaWhiteLabel.Domain.Common;

namespace AzuliaWhiteLabel.Domain.Branding;

public static class BrandingErrors
{
    public static readonly Error ProductNameInvalid = Error.Validation("Branding.ProductNameInvalid");
    public static readonly Error ColorInvalid = Error.Validation("Branding.ColorInvalid");
    public static readonly Error PrimaryContrastTooLow = Error.Validation("Branding.PrimaryContrastTooLow");
    public static readonly Error AccentContrastTooLow = Error.Validation("Branding.AccentContrastTooLow");
    public static readonly Error SidebarContrastTooLow = Error.Validation("Branding.SidebarContrastTooLow");
    public static readonly Error FontNotAllowed = Error.Validation("Branding.FontNotAllowed");
    public static readonly Error ModuleLabelInvalid = Error.Validation("Branding.ModuleLabelInvalid");
    public static readonly Error TermInvalid = Error.Validation("Branding.TermInvalid");
    public static readonly Error AssetTypeNotAllowed = Error.Validation("Branding.AssetTypeNotAllowed");
    public static readonly Error AssetTooLarge = Error.Validation("Branding.AssetTooLarge");
    public static readonly Error AssetNotFound = Error.NotFound("Branding.AssetNotFound");
    public static readonly Error PlatformBrandLocked = Error.Forbidden("Branding.PlatformBrandLocked");
}
