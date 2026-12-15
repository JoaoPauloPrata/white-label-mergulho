using AzuliaWhiteLabel.Application.Common.Interfaces;
using AzuliaWhiteLabel.Application.Wall;
using Dapper;

namespace AzuliaWhiteLabel.Infrastructure.Persistence.Wall;

internal sealed class WallStore(DbSession session, ITenantContext tenant) : IWallStore
{
    public async Task<IReadOnlyList<WallPostDto>> ListAsync(Guid schoolId, Guid viewerId, DateOnly monthStart, CancellationToken ct)
    {
        const string sql = """
            select w.id, w.author_id, coalesce(p.full_name, '') as author_name, w.content, w.image_path, w.created_at,
                   (select count(*) from wall_likes l where l.tenant_id = w.tenant_id and l.post_id = w.id)::int as likes,
                   exists (select 1 from wall_likes l where l.tenant_id = w.tenant_id and l.post_id = w.id and l.user_id = @ViewerId) as liked_by_me
            from wall_posts w left join profiles p on p.user_id = w.author_id
            where w.tenant_id = @TenantId and w.school_id = @SchoolId
              and w.created_at >= @From and w.created_at < @To
            order by w.created_at desc;

            select c.id, c.post_id, coalesce(p.full_name, '') as author_name, c.content, c.created_at
            from wall_comments c join wall_posts w on w.tenant_id = c.tenant_id and w.id = c.post_id
            left join profiles p on p.user_id = c.author_id
            where c.tenant_id = @TenantId and w.school_id = @SchoolId and w.created_at >= @From and w.created_at < @To
            order by c.created_at;
            """;
        var from = new DateTimeOffset(monthStart.ToDateTime(TimeOnly.MinValue), TimeSpan.FromHours(-3));
        await using var grid = await (await session.GetConnectionAsync(ct)).QueryMultipleAsync(new CommandDefinition(sql,
            new { tenant.TenantId, SchoolId = schoolId, ViewerId = viewerId, From = from.ToUniversalTime(), To = from.AddMonths(1).ToUniversalTime() },
            session.Transaction, cancellationToken: ct));
        var posts = (await grid.ReadAsync<PostRow>()).ToList();
        var comments = (await grid.ReadAsync<CommentRow>()).ToLookup(c => c.PostId);
        return posts.Select(p => new WallPostDto(p.Id, p.AuthorId, p.AuthorName, p.Content, p.ImagePath, p.CreatedAt, p.Likes,
            p.LikedByMe, comments[p.Id].Select(c => new WallCommentDto(c.Id, c.AuthorName, c.Content, c.CreatedAt)).ToList(),
            false)).ToList();
    }

    public async Task<WallPostRow?> GetAsync(Guid schoolId, Guid postId, CancellationToken ct)
        => await (await session.GetConnectionAsync(ct)).QuerySingleOrDefaultAsync<WallPostRow>(new CommandDefinition("""
            select id, school_id, author_id, content, image_path, created_at, updated_at from wall_posts
            where tenant_id = @TenantId and school_id = @SchoolId and id = @Id;
            """, new { tenant.TenantId, SchoolId = schoolId, Id = postId }, session.Transaction, cancellationToken: ct));

    public async Task AddAsync(WallPostRow post, CancellationToken ct)
        => await (await session.GetConnectionAsync(ct)).ExecuteAsync(new CommandDefinition("""
            insert into wall_posts (id, tenant_id, school_id, author_id, content, image_path, created_at, updated_at)
            values (@Id, @TenantId, @SchoolId, @AuthorId, @Content, @ImagePath, @CreatedAt, @UpdatedAt);
            """, new { post.Id, tenant.TenantId, post.SchoolId, post.AuthorId, post.Content, post.ImagePath, post.CreatedAt, post.UpdatedAt },
            session.Transaction, cancellationToken: ct));

    public async Task UpdateAsync(WallPostRow post, CancellationToken ct)
        => await (await session.GetConnectionAsync(ct)).ExecuteAsync(new CommandDefinition(
            "update wall_posts set content = @Content, updated_at = @UpdatedAt where tenant_id = @TenantId and school_id = @SchoolId and id = @Id;",
            new { post.Content, post.UpdatedAt, tenant.TenantId, post.SchoolId, post.Id }, session.Transaction, cancellationToken: ct));

    public async Task DeleteAsync(Guid schoolId, Guid postId, CancellationToken ct)
        => await (await session.GetConnectionAsync(ct)).ExecuteAsync(new CommandDefinition(
            "delete from wall_posts where tenant_id = @TenantId and school_id = @SchoolId and id = @Id;",
            new { tenant.TenantId, SchoolId = schoolId, Id = postId }, session.Transaction, cancellationToken: ct));

    public async Task<bool> ToggleLikeAsync(Guid postId, Guid userId, DateTimeOffset now, CancellationToken ct)
    {
        var connection = await session.GetConnectionAsync(ct);
        var removed = await connection.ExecuteAsync(new CommandDefinition(
            "delete from wall_likes where tenant_id = @TenantId and post_id = @PostId and user_id = @UserId;",
            new { tenant.TenantId, PostId = postId, UserId = userId }, session.Transaction, cancellationToken: ct));
        if (removed > 0) return false;
        await connection.ExecuteAsync(new CommandDefinition("""
            insert into wall_likes (tenant_id, post_id, user_id, created_at) values (@TenantId, @PostId, @UserId, @Now)
            on conflict do nothing;
            """, new { tenant.TenantId, PostId = postId, UserId = userId, Now = now }, session.Transaction, cancellationToken: ct));
        return true;
    }

    public async Task AddCommentAsync(Guid postId, Guid userId, string content, DateTimeOffset now, CancellationToken ct)
        => await (await session.GetConnectionAsync(ct)).ExecuteAsync(new CommandDefinition("""
            insert into wall_comments (id, tenant_id, post_id, author_id, content, created_at)
            values (@Id, @TenantId, @PostId, @UserId, @Content, @Now);
            """, new { Id = Guid.CreateVersion7(), tenant.TenantId, PostId = postId, UserId = userId, Content = content, Now = now },
            session.Transaction, cancellationToken: ct));

    public async Task<IReadOnlyList<Guid>> SchoolMembersAsync(Guid schoolId, CancellationToken ct)
        => (await (await session.GetConnectionAsync(ct)).QueryAsync<Guid>(new CommandDefinition(
            "select user_id from school_members where tenant_id = @TenantId and school_id = @SchoolId and is_active and role <> 'licensee';",
            new { tenant.TenantId, SchoolId = schoolId }, session.Transaction, cancellationToken: ct))).ToList();

    private sealed record PostRow(Guid Id, Guid AuthorId, string AuthorName, string Content, string? ImagePath, DateTimeOffset CreatedAt,
        int Likes, bool LikedByMe);

    private sealed record CommentRow(Guid Id, Guid PostId, string AuthorName, string Content, DateTimeOffset CreatedAt);
}
