using AzuliaWhiteLabel.Application.Common.Interfaces;
using AzuliaWhiteLabel.Application.Tenants;
using AzuliaWhiteLabel.Domain.Branding;
using AzuliaWhiteLabel.Domain.Common;
using Mediator;

namespace AzuliaWhiteLabel.Application.Branding.Commands.BrandAssets;

/// <summary>Uploads the logo, favicon or login image of the request tenant.</summary>
/// <param name="Asset">"logo", "favicon" or "loginImage".</param>
public sealed record UploadBrandAssetCommand(string Asset, Stream Content, long Length) : ICommand<Result>;

public sealed record RemoveBrandAssetCommand(string Asset) : ICommand<Result>;

/// <summary>Reads an uploaded asset of the request tenant (anonymous: it is shown on the login page).</summary>
public sealed record GetBrandAssetQuery(string Asset) : IQuery<Result<StoredFile>>;

/// <summary>Accepted formats, detected from the file content (never from the name or the declared type).</summary>
internal static class BrandAssetRules
{
    // SVG is refused on purpose: it can carry scripts.
    public static long MaxBytes(BrandAsset asset) => asset == BrandAsset.LoginImage ? 5 * 1024 * 1024 : 2 * 1024 * 1024;

    public static string? DetectContentType(ReadOnlySpan<byte> head)
    {
        if (head.StartsWith((byte[])[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A])) return "image/png";
        if (head.StartsWith((byte[])[0xFF, 0xD8, 0xFF])) return "image/jpeg";
        if (head.Length >= 12 && head[..4].SequenceEqual("RIFF"u8) && head[8..12].SequenceEqual("WEBP"u8)) return "image/webp";
        if (head.StartsWith((byte[])[0x00, 0x00, 0x01, 0x00])) return "image/x-icon";
        return null;
    }

    public static bool TryParse(string value, out BrandAsset asset)
        => UpdateBranding.UpdateBrandingHandler.TryParseEnum(value, out asset);
}

internal sealed class UploadBrandAssetHandler(
    ITenantBrandingRepository repository, IBrandingQueries queries, IFileStorage storage, ITenantContext tenant,
    ITenantRepository tenants, TimeProvider clock) : ICommandHandler<UploadBrandAssetCommand, Result>
{
    public async ValueTask<Result> Handle(UploadBrandAssetCommand command, CancellationToken ct)
    {
        if (await BrandingLock.IsLockedAsync(tenants, tenant, ct))
            return Result.Failure(BrandingErrors.PlatformBrandLocked);
        if (!BrandAssetRules.TryParse(command.Asset, out var asset))
            return Result.Failure(BrandingErrors.AssetNotFound);
        if (command.Length > BrandAssetRules.MaxBytes(asset))
            return Result.Failure(BrandingErrors.AssetTooLarge);

        using var buffer = new MemoryStream();
        await command.Content.CopyToAsync(buffer, ct);
        if (buffer.Length == 0 || buffer.Length > BrandAssetRules.MaxBytes(asset))
            return Result.Failure(BrandingErrors.AssetTooLarge);

        var contentType = BrandAssetRules.DetectContentType(buffer.GetBuffer().AsSpan(0, (int)Math.Min(buffer.Length, 16)));
        if (contentType is null || (contentType == "image/x-icon" && asset != BrandAsset.Favicon))
            return Result.Failure(BrandingErrors.AssetTypeNotAllowed);

        var now = clock.GetUtcNow();
        var branding = await repository.GetAsync(ct);
        var path = $"{tenant.TenantId}/branding/{command.Asset}-{now.ToUnixTimeMilliseconds()}";
        buffer.Position = 0;
        await storage.SaveAsync(path, buffer, contentType, ct);

        var previous = branding.RemoveAsset(asset, now);
        branding.SetAsset(asset, path, now);
        await repository.SaveAsync(branding, ct);
        queries.Invalidate();

        // The old file goes only after the new path is saved; a failure here leaves an orphan, never a broken brand.
        if (previous is not null) await storage.DeleteAsync(previous, ct);
        return Result.Success();
    }
}

internal sealed class RemoveBrandAssetHandler(
    ITenantBrandingRepository repository, IBrandingQueries queries, IFileStorage storage, ITenantContext tenant,
    ITenantRepository tenants, TimeProvider clock)
    : ICommandHandler<RemoveBrandAssetCommand, Result>
{
    public async ValueTask<Result> Handle(RemoveBrandAssetCommand command, CancellationToken ct)
    {
        if (await BrandingLock.IsLockedAsync(tenants, tenant, ct))
            return Result.Failure(BrandingErrors.PlatformBrandLocked);
        if (!BrandAssetRules.TryParse(command.Asset, out var asset))
            return Result.Failure(BrandingErrors.AssetNotFound);

        var branding = await repository.GetAsync(ct);
        var path = branding.RemoveAsset(asset, clock.GetUtcNow());
        if (path is null)
            return Result.Failure(BrandingErrors.AssetNotFound);

        await repository.SaveAsync(branding, ct);
        queries.Invalidate();
        await storage.DeleteAsync(path, ct);
        return Result.Success();
    }
}

internal sealed class GetBrandAssetHandler(ITenantBrandingRepository repository, IFileStorage storage)
    : IQueryHandler<GetBrandAssetQuery, Result<StoredFile>>
{
    public async ValueTask<Result<StoredFile>> Handle(GetBrandAssetQuery query, CancellationToken ct)
    {
        if (!BrandAssetRules.TryParse(query.Asset, out var asset))
            return Result.Failure<StoredFile>(BrandingErrors.AssetNotFound);

        var branding = await repository.GetAsync(ct);
        if (!branding.Assets.TryGetValue(asset, out var path))
            return Result.Failure<StoredFile>(BrandingErrors.AssetNotFound);

        return await storage.OpenAsync(path, ct) is { } file
            ? Result.Success(file)
            : Result.Failure<StoredFile>(BrandingErrors.AssetNotFound);
    }
}
