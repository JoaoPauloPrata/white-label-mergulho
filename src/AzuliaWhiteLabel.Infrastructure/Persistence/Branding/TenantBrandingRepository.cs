using System.Text.Json;
using AzuliaWhiteLabel.Application.Branding;
using AzuliaWhiteLabel.Application.Common.Interfaces;
using AzuliaWhiteLabel.Domain.Branding;
using Dapper;

namespace AzuliaWhiteLabel.Infrastructure.Persistence.Branding;

internal sealed class TenantBrandingRepository(DbSession session, ITenantContext tenant, TimeProvider clock)
    : ITenantBrandingRepository
{
    public async Task<TenantBranding> GetAsync(CancellationToken ct)
    {
        var row = await BrandingRows.LoadAsync(session, tenant.TenantId, ct);
        return row?.ToDomain() ?? TenantBranding.CreateDefault(tenant.TenantId, clock.GetUtcNow());
    }

    public async Task SaveAsync(TenantBranding branding, CancellationToken ct)
    {
        if (branding.TenantId != tenant.TenantId)
            throw new InvalidOperationException("The branding belongs to another tenant.");

        const string sql = """
            insert into tenant_branding
                (tenant_id, product_name, primary_color, primary_foreground, accent_color, accent_foreground, radius,
                 font, sidebar_color, sidebar_foreground, logo_path, favicon_path, login_image_path, module_labels,
                 terms, version, updated_at)
            values
                (@TenantId, @ProductName, @PrimaryColor, @PrimaryForeground, @AccentColor, @AccentForeground, @Radius,
                 @Font, @SidebarColor, @SidebarForeground, @LogoPath, @FaviconPath, @LoginImagePath, cast(@ModuleLabels as jsonb), cast(@Terms as jsonb),
                 @Version, @UpdatedAt)
            on conflict (tenant_id) do update set
                product_name = excluded.product_name, primary_color = excluded.primary_color,
                primary_foreground = excluded.primary_foreground, accent_color = excluded.accent_color,
                accent_foreground = excluded.accent_foreground, radius = excluded.radius, font = excluded.font,
                sidebar_color = excluded.sidebar_color, sidebar_foreground = excluded.sidebar_foreground,
                logo_path = excluded.logo_path, favicon_path = excluded.favicon_path,
                login_image_path = excluded.login_image_path, module_labels = excluded.module_labels,
                terms = excluded.terms, version = excluded.version, updated_at = excluded.updated_at;
            """;

        var connection = await session.GetConnectionAsync(ct);
        await connection.ExecuteAsync(new CommandDefinition(sql, BrandingRow.FromDomain(branding), session.Transaction,
            cancellationToken: ct));
    }
}

internal static class BrandingRows
{
    public static async Task<BrandingRow?> LoadAsync(DbSession session, Guid tenantId, CancellationToken ct)
    {
        const string sql = """
            select tenant_id, product_name, primary_color, primary_foreground, accent_color, accent_foreground, radius,
                   font, sidebar_color, sidebar_foreground, logo_path, favicon_path, login_image_path,
                   module_labels::text as module_labels,
                   terms::text as terms, version, updated_at
            from tenant_branding where tenant_id = @TenantId;
            """;

        var connection = await session.GetConnectionAsync(ct);
        return await connection.QuerySingleOrDefaultAsync<BrandingRow>(new CommandDefinition(
            sql, new { TenantId = tenantId }, session.Transaction, cancellationToken: ct));
    }
}

internal sealed class BrandingRow
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public Guid TenantId { get; init; }
    public string? ProductName { get; init; }
    public string? PrimaryColor { get; init; }
    public string? PrimaryForeground { get; init; }
    public string? AccentColor { get; init; }
    public string? AccentForeground { get; init; }
    public string Radius { get; init; } = "medium";
    public string Font { get; init; } = "system";
    public string? SidebarColor { get; init; }
    public string? SidebarForeground { get; init; }
    public string? LogoPath { get; init; }
    public string? FaviconPath { get; init; }
    public string? LoginImagePath { get; init; }
    public string ModuleLabels { get; init; } = "{}";
    public string Terms { get; init; } = "{}";
    public int Version { get; init; }
    public DateTimeOffset UpdatedAt { get; init; }

    public TenantBranding ToDomain()
    {
        var labels = JsonSerializer.Deserialize<Dictionary<string, string>>(ModuleLabels, Json)!
            .Where(p => TryParse<ModuleKey>(p.Key, out _))
            .ToDictionary(p => Parse<ModuleKey>(p.Key), p => p.Value);

        var terms = JsonSerializer.Deserialize<Dictionary<string, StoredTerm>>(Terms, Json)!
            .Where(p => TryParse<TermKey>(p.Key, out _))
            .ToDictionary(p => Parse<TermKey>(p.Key),
                p => new Term(p.Value.Singular, p.Value.Plural, Parse<GrammaticalGender>(p.Value.Gender)));

        var assets = new Dictionary<BrandAsset, string>();
        if (LogoPath is not null) assets[BrandAsset.Logo] = LogoPath;
        if (FaviconPath is not null) assets[BrandAsset.Favicon] = FaviconPath;
        if (LoginImagePath is not null) assets[BrandAsset.LoginImage] = LoginImagePath;

        return TenantBranding.Restore(TenantId, ProductName,
            PrimaryColor is null ? null : HexColor.Restore(PrimaryColor),
            PrimaryForeground is null ? null : HexColor.Restore(PrimaryForeground),
            AccentColor is null ? null : HexColor.Restore(AccentColor),
            AccentForeground is null ? null : HexColor.Restore(AccentForeground),
            DbEnum.Parse<RadiusPreset>(Radius), Font,
            SidebarColor is null ? null : HexColor.Restore(SidebarColor),
            SidebarForeground is null ? null : HexColor.Restore(SidebarForeground),
            Version, UpdatedAt, labels, terms, assets);
    }

    public static BrandingRow FromDomain(TenantBranding b) => new()
    {
        TenantId = b.TenantId,
        ProductName = b.ProductName,
        PrimaryColor = b.PrimaryColor?.Value,
        PrimaryForeground = b.PrimaryForeground?.Value,
        AccentColor = b.AccentColor?.Value,
        AccentForeground = b.AccentForeground?.Value,
        Radius = DbEnum.Format(b.Radius),
        Font = b.Font,
        SidebarColor = b.SidebarColor?.Value,
        SidebarForeground = b.SidebarForeground?.Value,
        LogoPath = b.Assets.GetValueOrDefault(BrandAsset.Logo),
        FaviconPath = b.Assets.GetValueOrDefault(BrandAsset.Favicon),
        LoginImagePath = b.Assets.GetValueOrDefault(BrandAsset.LoginImage),
        ModuleLabels = JsonSerializer.Serialize(b.ModuleLabels.ToDictionary(p => Name(p.Key), p => p.Value)),
        Terms = JsonSerializer.Serialize(b.Terms.ToDictionary(p => Name(p.Key),
            p => new StoredTerm(p.Value.Singular, p.Value.Plural, Name(p.Value.Gender))), Json),
        Version = b.Version,
        UpdatedAt = b.UpdatedAt
    };

    public static string Name<T>(T value) where T : struct, Enum => JsonNamingPolicy.CamelCase.ConvertName(value.ToString());

    private static bool TryParse<T>(string name, out T value) where T : struct, Enum
    {
        foreach (var candidate in Enum.GetValues<T>())
        {
            if (Name(candidate) == name) { value = candidate; return true; }
        }
        value = default;
        return false;
    }

    private static T Parse<T>(string name) where T : struct, Enum
        => TryParse<T>(name, out var value) ? value : throw new InvalidOperationException($"Unknown {typeof(T).Name} '{name}'.");

    private sealed record StoredTerm(string Singular, string Plural, string Gender);
}
