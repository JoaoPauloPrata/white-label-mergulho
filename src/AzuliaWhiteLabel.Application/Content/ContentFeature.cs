using System.Text.Json;
using AzuliaWhiteLabel.Application.Common.Interfaces;
using AzuliaWhiteLabel.Domain.Common;
using Mediator;

namespace AzuliaWhiteLabel.Application.Content;

/// <summary>Sections of the content module. Library sections are for the staff; Family is also for licensees.</summary>
public enum ContentSection
{
    Library,
    Tools,
    Updates,
    Family
}

public static class ContentErrors
{
    public static readonly Error SectionUnknown = Error.NotFound("Content.SectionUnknown");
    public static readonly Error FolderNotFound = Error.NotFound("Content.FolderNotFound");
    public static readonly Error ItemNotFound = Error.NotFound("Content.ItemNotFound");
    public static readonly Error FolderInvalid = Error.Validation("Content.FolderInvalid");
    public static readonly Error ItemInvalid = Error.Validation("Content.ItemInvalid");
    public static readonly Error CategoryInvalid = Error.Validation("Content.CategoryInvalid");
    public static readonly Error DownloadNotAllowed = Error.Forbidden("Content.DownloadNotAllowed");
}

/// <summary>Content of the request tenant. Every statement filters by tenant and section.</summary>
public interface IContentStore
{
    Task<IReadOnlyList<ContentCategoryDto>> CategoriesAsync(ContentSection section, CancellationToken ct);
    Task AddCategoryAsync(ContentSection section, Guid id, string name, DateTimeOffset now, CancellationToken ct);
    Task DeleteCategoryAsync(ContentSection section, Guid id, CancellationToken ct);

    /// <summary>Folders with their items; drafts only when <paramref name="includeDrafts"/>.</summary>
    Task<IReadOnlyList<ContentFolderDto>> ListAsync(ContentSection section, bool includeDrafts, string? search, CancellationToken ct);

    Task<bool> FolderExistsAsync(ContentSection section, Guid folderId, CancellationToken ct);
    Task SaveFolderAsync(ContentSection section, Guid id, ContentFolderInput input, DateTimeOffset now, CancellationToken ct);
    Task DeleteFolderAsync(ContentSection section, Guid id, CancellationToken ct);
    Task<IReadOnlyList<string>> FolderFilesAsync(ContentSection section, Guid id, CancellationToken ct);

    Task AddItemAsync(Guid folderId, Guid id, string title, string kind, string? url, string? filePath, bool allowDownload,
        DateTimeOffset now, CancellationToken ct);
    Task<ContentItemRow?> GetItemAsync(ContentSection section, Guid itemId, bool includeDrafts, CancellationToken ct);
    Task DeleteItemAsync(Guid itemId, CancellationToken ct);
}

public sealed record ContentCategoryDto(Guid Id, string Name);

/// <param name="Url">For videos, the external URL; for PDFs, null (open through the item link endpoint).</param>
public sealed record ContentItemDto(Guid Id, string Title, string Kind, string? Url, bool HasFile, bool AllowDownload);

public sealed record ContentFolderDto(
    Guid Id, Guid? CategoryId, string? CategoryName, string Title, string? Description, Guid? LevelId, Guid? AudienceId,
    string? AgeRange, int? RefMonth, int? RefYear, bool IsPublished, DateTimeOffset UpdatedAt, IReadOnlyList<ContentItemDto> Items);

public sealed record ContentFolderInput(
    Guid? CategoryId, string Title, string? Description, Guid? LevelId, Guid? AudienceId, string? AgeRange, int? RefMonth,
    int? RefYear, bool IsPublished);

public sealed record ContentItemRow(Guid Id, string Title, string Kind, string? Url, string? FilePath, bool AllowDownload);

public sealed record ListContentQuery(string Section, bool Manage, string? Search) : IQuery<Result<IReadOnlyList<ContentFolderDto>>>;
public sealed record ListContentCategoriesQuery(string Section) : IQuery<Result<IReadOnlyList<ContentCategoryDto>>>;
public sealed record AddContentCategoryCommand(string Section, string Name) : ICommand<Result<Guid>>;
public sealed record DeleteContentCategoryCommand(string Section, Guid Id) : ICommand<Result>;
public sealed record SaveContentFolderCommand(string Section, Guid? Id, ContentFolderInput Input) : ICommand<Result<Guid>>;
public sealed record DeleteContentFolderCommand(string Section, Guid Id) : ICommand<Result>;

/// <summary>A video (external https URL) or a PDF (uploaded file or https URL).</summary>
public sealed record AddContentItemCommand(string Section, Guid FolderId, string Title, string Kind, string? Url,
    Stream? File, long FileLength, bool AllowDownload) : ICommand<Result<Guid>>;

public sealed record DeleteContentItemCommand(string Section, Guid Id) : ICommand<Result>;

/// <summary>Temporary link to the PDF of an item. Without download permission it opens inline only.</summary>
public sealed record GetContentItemLinkQuery(string Section, Guid Id, bool Manage) : IQuery<Result<string>>;

internal static class ContentRules
{
    public const long MaxFileBytes = 20 * 1024 * 1024;

    public static bool TryParse(string value, out ContentSection section)
    {
        foreach (var candidate in Enum.GetValues<ContentSection>())
            if (JsonNamingPolicy.CamelCase.ConvertName(candidate.ToString()) == value) { section = candidate; return true; }
        section = default;
        return false;
    }

    public static bool IsHttpsUrl(string? url)
        => Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps && url!.Length <= 1000;

    public static bool IsPdf(ReadOnlySpan<byte> head) => head.StartsWith("%PDF"u8);
}

internal sealed class ListContentHandler(IContentStore store) : IQueryHandler<ListContentQuery, Result<IReadOnlyList<ContentFolderDto>>>
{
    public async ValueTask<Result<IReadOnlyList<ContentFolderDto>>> Handle(ListContentQuery query, CancellationToken ct)
        => ContentRules.TryParse(query.Section, out var section)
            ? Result.Success(await store.ListAsync(section, query.Manage, query.Search, ct))
            : Result.Failure<IReadOnlyList<ContentFolderDto>>(ContentErrors.SectionUnknown);
}

internal sealed class ListContentCategoriesHandler(IContentStore store) : IQueryHandler<ListContentCategoriesQuery, Result<IReadOnlyList<ContentCategoryDto>>>
{
    public async ValueTask<Result<IReadOnlyList<ContentCategoryDto>>> Handle(ListContentCategoriesQuery query, CancellationToken ct)
        => ContentRules.TryParse(query.Section, out var section)
            ? Result.Success(await store.CategoriesAsync(section, ct))
            : Result.Failure<IReadOnlyList<ContentCategoryDto>>(ContentErrors.SectionUnknown);
}

internal sealed class AddContentCategoryHandler(IContentStore store, TimeProvider clock) : ICommandHandler<AddContentCategoryCommand, Result<Guid>>
{
    public async ValueTask<Result<Guid>> Handle(AddContentCategoryCommand command, CancellationToken ct)
    {
        if (!ContentRules.TryParse(command.Section, out var section)) return Result.Failure<Guid>(ContentErrors.SectionUnknown);
        var name = command.Name?.Trim() ?? string.Empty;
        if (name.Length is 0 or > 60) return Result.Failure<Guid>(ContentErrors.CategoryInvalid);
        if ((await store.CategoriesAsync(section, ct)).Any(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase)))
            return Result.Failure<Guid>(ContentErrors.CategoryInvalid);
        var id = Guid.CreateVersion7();
        await store.AddCategoryAsync(section, id, name, clock.GetUtcNow(), ct);
        return Result.Success(id);
    }
}

internal sealed class DeleteContentCategoryHandler(IContentStore store) : ICommandHandler<DeleteContentCategoryCommand, Result>
{
    public async ValueTask<Result> Handle(DeleteContentCategoryCommand command, CancellationToken ct)
    {
        if (!ContentRules.TryParse(command.Section, out var section)) return Result.Failure(ContentErrors.SectionUnknown);
        await store.DeleteCategoryAsync(section, command.Id, ct);
        return Result.Success();
    }
}

internal sealed class SaveContentFolderHandler(IContentStore store, TimeProvider clock) : ICommandHandler<SaveContentFolderCommand, Result<Guid>>
{
    public async ValueTask<Result<Guid>> Handle(SaveContentFolderCommand command, CancellationToken ct)
    {
        if (!ContentRules.TryParse(command.Section, out var section)) return Result.Failure<Guid>(ContentErrors.SectionUnknown);
        var input = command.Input with { Title = command.Input.Title?.Trim() ?? string.Empty };
        if (input.Title.Length is 0 or > 160 || input.Description is { Length: > 2000 } || input.AgeRange is { Length: > 40 }
            || input.RefMonth is < 1 or > 12 || input.RefYear is < 2000 or > 2100)
            return Result.Failure<Guid>(ContentErrors.FolderInvalid);
        if (input.CategoryId is { } category && (await store.CategoriesAsync(section, ct)).All(c => c.Id != category))
            return Result.Failure<Guid>(ContentErrors.CategoryInvalid);
        if (command.Id is { } existing && !await store.FolderExistsAsync(section, existing, ct))
            return Result.Failure<Guid>(ContentErrors.FolderNotFound);

        var id = command.Id ?? Guid.CreateVersion7();
        await store.SaveFolderAsync(section, id, input, clock.GetUtcNow(), ct);
        return Result.Success(id);
    }
}

internal sealed class DeleteContentFolderHandler(IContentStore store, IFileStorage storage) : ICommandHandler<DeleteContentFolderCommand, Result>
{
    public async ValueTask<Result> Handle(DeleteContentFolderCommand command, CancellationToken ct)
    {
        if (!ContentRules.TryParse(command.Section, out var section)) return Result.Failure(ContentErrors.SectionUnknown);
        if (!await store.FolderExistsAsync(section, command.Id, ct)) return Result.Failure(ContentErrors.FolderNotFound);
        var files = await store.FolderFilesAsync(section, command.Id, ct);
        await store.DeleteFolderAsync(section, command.Id, ct);
        foreach (var file in files) await storage.DeleteAsync(file, ct);
        return Result.Success();
    }
}

internal sealed class AddContentItemHandler(IContentStore store, IFileStorage storage, ITenantContext tenant, TimeProvider clock)
    : ICommandHandler<AddContentItemCommand, Result<Guid>>
{
    public async ValueTask<Result<Guid>> Handle(AddContentItemCommand command, CancellationToken ct)
    {
        if (!ContentRules.TryParse(command.Section, out var section)) return Result.Failure<Guid>(ContentErrors.SectionUnknown);
        if (!await store.FolderExistsAsync(section, command.FolderId, ct)) return Result.Failure<Guid>(ContentErrors.FolderNotFound);
        var title = command.Title?.Trim() ?? string.Empty;
        if (title.Length is 0 or > 160 || command.Kind is not ("video" or "pdf")) return Result.Failure<Guid>(ContentErrors.ItemInvalid);

        var id = Guid.CreateVersion7();
        string? url = null, path = null;
        if (command.File is not null)
        {
            if (command.Kind != "pdf" || command.FileLength is 0 or > ContentRules.MaxFileBytes) return Result.Failure<Guid>(ContentErrors.ItemInvalid);
            using var buffer = new MemoryStream();
            await command.File.CopyToAsync(buffer, ct);
            if (!ContentRules.IsPdf(buffer.GetBuffer().AsSpan(0, (int)Math.Min(buffer.Length, 8))) || buffer.Length > ContentRules.MaxFileBytes)
                return Result.Failure<Guid>(ContentErrors.ItemInvalid);
            buffer.Position = 0;
            path = $"{tenant.TenantId}/content/{command.FolderId}/{id}.pdf";
            await storage.SaveAsync(path, buffer, "application/pdf", ct);
        }
        else if (ContentRules.IsHttpsUrl(command.Url)) url = command.Url;
        else return Result.Failure<Guid>(ContentErrors.ItemInvalid);

        await store.AddItemAsync(command.FolderId, id, title, command.Kind, url, path, command.AllowDownload, clock.GetUtcNow(), ct);
        return Result.Success(id);
    }
}

internal sealed class DeleteContentItemHandler(IContentStore store, IFileStorage storage) : ICommandHandler<DeleteContentItemCommand, Result>
{
    public async ValueTask<Result> Handle(DeleteContentItemCommand command, CancellationToken ct)
    {
        if (!ContentRules.TryParse(command.Section, out var section)) return Result.Failure(ContentErrors.SectionUnknown);
        var item = await store.GetItemAsync(section, command.Id, includeDrafts: true, ct);
        if (item is null) return Result.Failure(ContentErrors.ItemNotFound);
        await store.DeleteItemAsync(item.Id, ct);
        if (item.FilePath is not null) await storage.DeleteAsync(item.FilePath, ct);
        return Result.Success();
    }
}

internal sealed class GetContentItemLinkHandler(IContentStore store, IFileLinks links) : IQueryHandler<GetContentItemLinkQuery, Result<string>>
{
    public async ValueTask<Result<string>> Handle(GetContentItemLinkQuery query, CancellationToken ct)
    {
        if (!ContentRules.TryParse(query.Section, out var section)) return Result.Failure<string>(ContentErrors.SectionUnknown);
        var item = await store.GetItemAsync(section, query.Id, query.Manage, ct);
        if (item?.FilePath is null) return Result.Failure<string>(ContentErrors.ItemNotFound);
        return Result.Success(links.Create(item.FilePath, TimeSpan.FromMinutes(10)));
    }
}
