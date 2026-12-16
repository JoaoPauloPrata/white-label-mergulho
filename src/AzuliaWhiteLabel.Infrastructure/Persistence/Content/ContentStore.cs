using AzuliaWhiteLabel.Application.Common.Interfaces;
using AzuliaWhiteLabel.Application.Content;
using Dapper;

namespace AzuliaWhiteLabel.Infrastructure.Persistence.Content;

internal sealed class ContentStore(DbSession session, ITenantContext tenant) : IContentStore
{
    public async Task<IReadOnlyList<ContentCategoryDto>> CategoriesAsync(ContentSection section, CancellationToken ct)
        => (await (await session.GetConnectionAsync(ct)).QueryAsync<ContentCategoryDto>(new CommandDefinition(
            "select id, name from content_categories where tenant_id = @TenantId and section = @Section order by lower(name);",
            new { tenant.TenantId, Section = DbEnum.Format(section) }, session.Transaction, cancellationToken: ct))).ToList();

    public async Task AddCategoryAsync(ContentSection section, Guid id, string name, DateTimeOffset now, CancellationToken ct)
        => await (await session.GetConnectionAsync(ct)).ExecuteAsync(new CommandDefinition(
            "insert into content_categories (id, tenant_id, section, name, created_at) values (@Id, @TenantId, @Section, @Name, @Now);",
            new { Id = id, tenant.TenantId, Section = DbEnum.Format(section), Name = name, Now = now }, session.Transaction, cancellationToken: ct));

    public async Task DeleteCategoryAsync(ContentSection section, Guid id, CancellationToken ct)
        => await (await session.GetConnectionAsync(ct)).ExecuteAsync(new CommandDefinition("""
            update content_folders set category_id = null where tenant_id = @TenantId and category_id = @Id;
            delete from content_categories where tenant_id = @TenantId and section = @Section and id = @Id;
            """, new { tenant.TenantId, Section = DbEnum.Format(section), Id = id }, session.Transaction, cancellationToken: ct));

    public async Task<IReadOnlyList<ContentFolderDto>> ListAsync(ContentSection section, bool includeDrafts, string? search, CancellationToken ct)
    {
        const string sql = """
            select f.id, f.category_id, c.name as category_name, f.title, f.description, f.level_id, f.audience_id, f.age_range,
                   f.ref_month::int as ref_month, f.ref_year::int as ref_year, f.is_published, f.updated_at
            from content_folders f left join content_categories c on c.tenant_id = f.tenant_id and c.id = f.category_id
            where f.tenant_id = @TenantId and f.section = @Section and (@IncludeDrafts or f.is_published)
              and (cast(@Search as text) is null or f.title ilike '%' || @Search || '%'
                   or exists (select 1 from content_items i where i.tenant_id = f.tenant_id and i.folder_id = f.id
                              and i.title ilike '%' || @Search || '%'))
            order by f.ref_year desc nulls last, f.ref_month desc nulls last, f.updated_at desc;

            select i.id, i.folder_id, i.title, i.kind, i.url, i.file_path is not null as has_file, i.allow_download
            from content_items i join content_folders f on f.tenant_id = i.tenant_id and f.id = i.folder_id
            where i.tenant_id = @TenantId and f.section = @Section order by i.order_index;
            """;
        await using var grid = await (await session.GetConnectionAsync(ct)).QueryMultipleAsync(new CommandDefinition(sql, new
        {
            tenant.TenantId, Section = DbEnum.Format(section), IncludeDrafts = includeDrafts,
            Search = string.IsNullOrWhiteSpace(search) ? null : search.Trim()
        }, session.Transaction, cancellationToken: ct));
        var folders = (await grid.ReadAsync<FolderRow>()).ToList();
        var items = (await grid.ReadAsync<ItemRow>()).ToLookup(i => i.FolderId);
        return folders.Select(f => new ContentFolderDto(f.Id, f.CategoryId, f.CategoryName, f.Title, f.Description, f.LevelId,
            f.AudienceId, f.AgeRange, f.RefMonth, f.RefYear, f.IsPublished, f.UpdatedAt,
            items[f.Id].Select(i => new ContentItemDto(i.Id, i.Title, i.Kind, i.Url, i.HasFile, i.AllowDownload)).ToList())).ToList();
    }

    public async Task<bool> FolderExistsAsync(ContentSection section, Guid folderId, CancellationToken ct)
        => await (await session.GetConnectionAsync(ct)).ExecuteScalarAsync<bool>(new CommandDefinition(
            "select exists (select 1 from content_folders where tenant_id = @TenantId and section = @Section and id = @Id);",
            new { tenant.TenantId, Section = DbEnum.Format(section), Id = folderId }, session.Transaction, cancellationToken: ct));

    public async Task SaveFolderAsync(ContentSection section, Guid id, ContentFolderInput input, DateTimeOffset now, CancellationToken ct)
        => await (await session.GetConnectionAsync(ct)).ExecuteAsync(new CommandDefinition("""
            insert into content_folders (id, tenant_id, section, category_id, title, description, level_id, audience_id, age_range,
                                         ref_month, ref_year, is_published, created_at, updated_at)
            values (@Id, @TenantId, @Section, @CategoryId, @Title, @Description, @LevelId, @AudienceId, @AgeRange,
                    @RefMonth, @RefYear, @IsPublished, @Now, @Now)
            on conflict (id) do update set category_id = excluded.category_id, title = excluded.title,
                description = excluded.description, level_id = excluded.level_id, audience_id = excluded.audience_id,
                age_range = excluded.age_range, ref_month = excluded.ref_month, ref_year = excluded.ref_year,
                is_published = excluded.is_published, updated_at = excluded.updated_at
            where content_folders.tenant_id = @TenantId and content_folders.section = @Section;
            """, new
            {
                Id = id, tenant.TenantId, Section = DbEnum.Format(section), input.CategoryId, input.Title, input.Description,
                input.LevelId, input.AudienceId, input.AgeRange, RefMonth = (short?)input.RefMonth, RefYear = (short?)input.RefYear,
                input.IsPublished, Now = now
            }, session.Transaction, cancellationToken: ct));

    public async Task DeleteFolderAsync(ContentSection section, Guid id, CancellationToken ct)
        => await (await session.GetConnectionAsync(ct)).ExecuteAsync(new CommandDefinition(
            "delete from content_folders where tenant_id = @TenantId and section = @Section and id = @Id;",
            new { tenant.TenantId, Section = DbEnum.Format(section), Id = id }, session.Transaction, cancellationToken: ct));

    public async Task<IReadOnlyList<string>> FolderFilesAsync(ContentSection section, Guid id, CancellationToken ct)
        => (await (await session.GetConnectionAsync(ct)).QueryAsync<string>(new CommandDefinition(
            "select file_path from content_items where tenant_id = @TenantId and folder_id = @Id and file_path is not null;",
            new { tenant.TenantId, Id = id }, session.Transaction, cancellationToken: ct))).ToList();

    public async Task AddItemAsync(Guid folderId, Guid id, string title, string kind, string? url, string? filePath, bool allowDownload,
        DateTimeOffset now, CancellationToken ct)
        => await (await session.GetConnectionAsync(ct)).ExecuteAsync(new CommandDefinition("""
            insert into content_items (id, tenant_id, folder_id, title, kind, url, file_path, allow_download, order_index, created_at)
            values (@Id, @TenantId, @FolderId, @Title, @Kind, @Url, @FilePath, @AllowDownload,
                    (select coalesce(max(order_index), 0) + 1 from content_items where tenant_id = @TenantId and folder_id = @FolderId), @Now);
            """, new { Id = id, tenant.TenantId, FolderId = folderId, Title = title, Kind = kind, Url = url, FilePath = filePath,
            AllowDownload = allowDownload, Now = now }, session.Transaction, cancellationToken: ct));

    public async Task<ContentItemRow?> GetItemAsync(ContentSection section, Guid itemId, bool includeDrafts, CancellationToken ct)
        => await (await session.GetConnectionAsync(ct)).QuerySingleOrDefaultAsync<ContentItemRow>(new CommandDefinition("""
            select i.id, i.title, i.kind, i.url, i.file_path, i.allow_download
            from content_items i join content_folders f on f.tenant_id = i.tenant_id and f.id = i.folder_id
            where i.tenant_id = @TenantId and f.section = @Section and i.id = @Id and (@IncludeDrafts or f.is_published);
            """, new { tenant.TenantId, Section = DbEnum.Format(section), Id = itemId, IncludeDrafts = includeDrafts },
            session.Transaction, cancellationToken: ct));

    public async Task DeleteItemAsync(Guid itemId, CancellationToken ct)
        => await (await session.GetConnectionAsync(ct)).ExecuteAsync(new CommandDefinition(
            "delete from content_items where tenant_id = @TenantId and id = @Id;", new { tenant.TenantId, Id = itemId },
            session.Transaction, cancellationToken: ct));

    private sealed record FolderRow(Guid Id, Guid? CategoryId, string? CategoryName, string Title, string? Description, Guid? LevelId,
        Guid? AudienceId, string? AgeRange, int? RefMonth, int? RefYear, bool IsPublished, DateTimeOffset UpdatedAt);

    private sealed record ItemRow(Guid Id, Guid FolderId, string Title, string Kind, string? Url, bool HasFile, bool AllowDownload);
}
