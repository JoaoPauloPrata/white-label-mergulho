using AzuliaWhiteLabel.Application.Branding;
using AzuliaWhiteLabel.Application.Common.Interfaces;
using AzuliaWhiteLabel.Domain.Branding;
using Dapper;
using Microsoft.Extensions.Caching.Memory;

namespace AzuliaWhiteLabel.Infrastructure.Persistence.Branding;

/// <summary>
/// Branding is read by every page render and every error message, so it is cached per tenant. A change made
/// by this instance invalidates at once; other instances catch up within the TTL.
/// </summary>
internal sealed class BrandingQueries(DbSession session, ITenantContext tenant, BrandingCache cache, TimeProvider clock)
    : IBrandingQueries
{
    private static readonly TimeSpan Ttl = TimeSpan.FromSeconds(30);

    public async Task<BrandingDto> GetAsync(CancellationToken ct) => (await LoadAsync(ct)).Dto;

    public async Task<Vocabulary> GetVocabularyAsync(CancellationToken ct)
        => tenant.HasTenant ? (await LoadAsync(ct)).Vocabulary : Vocabulary.Default;

    public void Invalidate() => cache.Entries.Remove(tenant.TenantId);

    private async Task<CachedBranding> LoadAsync(CancellationToken ct)
    {
        if (cache.Entries.TryGetValue(tenant.TenantId, out CachedBranding? cached))
            return cached!;

        var row = await BrandingRows.LoadAsync(session, tenant.TenantId, ct);
        var branding = row?.ToDomain() ?? TenantBranding.CreateDefault(tenant.TenantId, clock.GetUtcNow());
        var tenantName = await TenantNameAsync(ct);

        var result = new CachedBranding(ToDto(branding, tenantName), new Vocabulary(branding.Terms));
        cache.Entries.Set(tenant.TenantId, result, new MemoryCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = Ttl,
            Size = 1
        });
        return result;
    }

    private async Task<string> TenantNameAsync(CancellationToken ct)
    {
        var connection = await session.GetConnectionAsync(ct);
        return await connection.ExecuteScalarAsync<string>(new CommandDefinition(
            "select name from tenants where id = @Id;", new { Id = tenant.TenantId }, session.Transaction,
            cancellationToken: ct)) ?? string.Empty;
    }

    private static BrandingDto ToDto(TenantBranding b, string tenantName)
    {
        string? AssetUrl(BrandAsset asset) => b.Assets.ContainsKey(asset)
            ? $"/api/tenant/assets/{BrandingRow.Name(asset)}?v={b.Version}"
            : null;

        TermDto Term(Term t) => new(t.Singular, t.Plural, BrandingRow.Name(t.Gender));

        var vocabulary = new Vocabulary(b.Terms);
        return new BrandingDto(
            b.ProductName ?? tenantName,
            b.Version,
            new ThemeDto(b.PrimaryColor?.Value, b.PrimaryForeground?.Value, b.AccentColor?.Value,
                b.AccentForeground?.Value, BrandingRow.Name(b.Radius), b.Font, b.SidebarColor?.Value,
                b.EffectiveSidebarForeground?.Value),
            new BrandAssetsDto(AssetUrl(BrandAsset.Logo), AssetUrl(BrandAsset.Favicon), AssetUrl(BrandAsset.LoginImage)),
            Enum.GetValues<ModuleKey>().ToDictionary(BrandingRow.Name,
                k => b.ModuleLabels.GetValueOrDefault(k) ?? BrandingCatalog.DefaultModuleLabels[k]),
            Enum.GetValues<TermKey>().ToDictionary(Vocabulary.KeyName, k => Term(vocabulary[k])),
            new BrandingOverridesDto(
                b.ProductName,
                b.SidebarForeground?.Value,
                b.ModuleLabels.ToDictionary(p => BrandingRow.Name(p.Key), p => p.Value),
                b.Terms.ToDictionary(p => Vocabulary.KeyName(p.Key), p => Term(p.Value)),
                BrandingCatalog.AllowedFonts,
                BrandingCatalog.DefaultModuleLabels.ToDictionary(p => BrandingRow.Name(p.Key), p => p.Value),
                BrandingCatalog.DefaultTerms.ToDictionary(p => Vocabulary.KeyName(p.Key), p => Term(p.Value))));
    }

    private sealed record CachedBranding(BrandingDto Dto, Vocabulary Vocabulary);
}

internal sealed class BrandingCache : IDisposable
{
    public MemoryCache Entries { get; } = new(new MemoryCacheOptions { SizeLimit = 10_000 });

    public void Dispose() => Entries.Dispose();
}
