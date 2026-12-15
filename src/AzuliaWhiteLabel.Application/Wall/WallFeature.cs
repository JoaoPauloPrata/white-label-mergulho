using AzuliaWhiteLabel.Application.Common.Interfaces;
using AzuliaWhiteLabel.Application.Notifications;
using AzuliaWhiteLabel.Domain.Access;
using AzuliaWhiteLabel.Domain.Common;
using AzuliaWhiteLabel.Domain.Notifications;
using Mediator;

namespace AzuliaWhiteLabel.Application.Wall;

public static class WallErrors
{
    public static readonly Error ContentInvalid = Error.Validation("Wall.ContentInvalid");
    public static readonly Error CommentInvalid = Error.Validation("Wall.CommentInvalid");
    public static readonly Error NotFound = Error.NotFound("Wall.NotFound");
    public static readonly Error NotAuthor = Error.Forbidden("Wall.NotAuthor");
    public static readonly Error ImageInvalid = Error.Validation("Wall.ImageInvalid");
}

/// <summary>Wall of the active school (task 091). Every statement is filtered by tenant and school.</summary>
public interface IWallStore
{
    Task<IReadOnlyList<WallPostDto>> ListAsync(Guid schoolId, Guid viewerId, DateOnly monthStart, CancellationToken ct);
    Task<WallPostRow?> GetAsync(Guid schoolId, Guid postId, CancellationToken ct);
    Task AddAsync(WallPostRow post, CancellationToken ct);
    Task UpdateAsync(WallPostRow post, CancellationToken ct);
    Task DeleteAsync(Guid schoolId, Guid postId, CancellationToken ct);
    Task<bool> ToggleLikeAsync(Guid postId, Guid userId, DateTimeOffset now, CancellationToken ct);
    Task AddCommentAsync(Guid postId, Guid userId, string content, DateTimeOffset now, CancellationToken ct);
    Task<IReadOnlyList<Guid>> SchoolMembersAsync(Guid schoolId, CancellationToken ct);
}

public sealed record WallPostRow(Guid Id, Guid SchoolId, Guid AuthorId, string Content, string? ImagePath,
    DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);

/// <param name="ImageUrl">Temporary signed link, valid for a few minutes.</param>
public sealed record WallPostDto(
    Guid Id, Guid AuthorId, string AuthorName, string Content, string? ImageUrl, DateTimeOffset CreatedAt, int Likes,
    bool LikedByMe, IReadOnlyList<WallCommentDto> Comments, bool CanEdit);

public sealed record WallCommentDto(Guid Id, string AuthorName, string Content, DateTimeOffset CreatedAt);

/// <param name="Month">Any day of the month to show (feed by month).</param>
public sealed record ListWallQuery(DateOnly Month) : IQuery<Result<IReadOnlyList<WallPostDto>>>;

public sealed record PublishPostCommand(string Content, Stream? Image, long ImageLength) : ICommand<Result<Guid>>;
public sealed record EditPostCommand(Guid Id, string Content) : ICommand<Result>;
public sealed record DeletePostCommand(Guid Id) : ICommand<Result>;
public sealed record ToggleLikeCommand(Guid Id) : ICommand<Result>;
public sealed record CommentPostCommand(Guid Id, string Content) : ICommand<Result>;

internal static class WallRules
{
    public const long MaxImageBytes = 5 * 1024 * 1024;

    public static string? Normalize(string? content, int max)
    {
        var trimmed = content?.Trim() ?? string.Empty;
        return trimmed.Length is 0 || trimmed.Length > max ? null : trimmed;
    }

    /// <summary>Managers and admins moderate the wall of their school.</summary>
    public static bool Moderates(ISchoolScope scope) => scope.Role is Role.Manager or Role.TenantAdmin or Role.PlatformAdmin;
}

internal sealed class ListWallHandler(IWallStore store, ISchoolScope scope, ICurrentUser user, IFileLinks links)
    : IQueryHandler<ListWallQuery, Result<IReadOnlyList<WallPostDto>>>
{
    public async ValueTask<Result<IReadOnlyList<WallPostDto>>> Handle(ListWallQuery query, CancellationToken ct)
    {
        var posts = await store.ListAsync(scope.SchoolId, user.UserId, new DateOnly(query.Month.Year, query.Month.Month, 1), ct);
        var moderates = WallRules.Moderates(scope);
        return Result.Success<IReadOnlyList<WallPostDto>>(posts.Select(p => p with
        {
            ImageUrl = p.ImageUrl is null ? null : links.Create(p.ImageUrl, TimeSpan.FromMinutes(10)),
            CanEdit = p.AuthorId == user.UserId || moderates
        }).ToList());
    }
}

internal sealed class PublishPostHandler(
    IWallStore store, IFileStorage storage, INotifier notifier, ISchoolScope scope, ITenantContext tenant, ICurrentUser user,
    TimeProvider clock) : ICommandHandler<PublishPostCommand, Result<Guid>>
{
    public async ValueTask<Result<Guid>> Handle(PublishPostCommand command, CancellationToken ct)
    {
        var content = WallRules.Normalize(command.Content, 4000);
        if (content is null) return Result.Failure<Guid>(WallErrors.ContentInvalid);

        var now = clock.GetUtcNow();
        var id = Guid.CreateVersion7();
        string? path = null;
        if (command.Image is not null)
        {
            if (command.ImageLength is 0 or > WallRules.MaxImageBytes) return Result.Failure<Guid>(WallErrors.ImageInvalid);
            using var buffer = new MemoryStream();
            await command.Image.CopyToAsync(buffer, ct);
            var type = ImageTypes.Detect(buffer.GetBuffer().AsSpan(0, (int)Math.Min(buffer.Length, 16)));
            if (type is null || buffer.Length > WallRules.MaxImageBytes) return Result.Failure<Guid>(WallErrors.ImageInvalid);
            buffer.Position = 0;
            path = $"{tenant.TenantId}/wall/{scope.SchoolId}/{id}";
            await storage.SaveAsync(path, buffer, type, ct);
        }

        await store.AddAsync(new WallPostRow(id, scope.SchoolId, user.UserId, content, path, now, now), ct);
        await notifier.NotifyAsync(scope.SchoolId, await store.SchoolMembersAsync(scope.SchoolId, ct), NotificationType.WallPost,
            new Dictionary<string, string> { ["postId"] = id.ToString() }, ct: ct);
        return Result.Success(id);
    }
}

internal sealed class EditPostHandler(IWallStore store, ISchoolScope scope, ICurrentUser user, TimeProvider clock)
    : ICommandHandler<EditPostCommand, Result>
{
    public async ValueTask<Result> Handle(EditPostCommand command, CancellationToken ct)
    {
        var post = await store.GetAsync(scope.SchoolId, command.Id, ct);
        if (post is null) return Result.Failure(WallErrors.NotFound);
        if (post.AuthorId != user.UserId) return Result.Failure(WallErrors.NotAuthor);
        var content = WallRules.Normalize(command.Content, 4000);
        if (content is null) return Result.Failure(WallErrors.ContentInvalid);
        await store.UpdateAsync(post with { Content = content, UpdatedAt = clock.GetUtcNow() }, ct);
        return Result.Success();
    }
}

internal sealed class DeletePostHandler(IWallStore store, IFileStorage storage, ISchoolScope scope, ICurrentUser user)
    : ICommandHandler<DeletePostCommand, Result>
{
    public async ValueTask<Result> Handle(DeletePostCommand command, CancellationToken ct)
    {
        var post = await store.GetAsync(scope.SchoolId, command.Id, ct);
        if (post is null) return Result.Failure(WallErrors.NotFound);
        if (post.AuthorId != user.UserId && !WallRules.Moderates(scope)) return Result.Failure(WallErrors.NotAuthor);
        await store.DeleteAsync(scope.SchoolId, post.Id, ct);
        if (post.ImagePath is not null) await storage.DeleteAsync(post.ImagePath, ct);
        return Result.Success();
    }
}

internal sealed class ToggleLikeHandler(IWallStore store, INotifier notifier, ISchoolScope scope, ICurrentUser user, TimeProvider clock)
    : ICommandHandler<ToggleLikeCommand, Result>
{
    public async ValueTask<Result> Handle(ToggleLikeCommand command, CancellationToken ct)
    {
        var post = await store.GetAsync(scope.SchoolId, command.Id, ct);
        if (post is null) return Result.Failure(WallErrors.NotFound);
        if (await store.ToggleLikeAsync(post.Id, user.UserId, clock.GetUtcNow(), ct))
            await notifier.NotifyAsync(scope.SchoolId, [post.AuthorId], NotificationType.WallLike,
                new Dictionary<string, string> { ["postId"] = post.Id.ToString() }, dedupKey: $"like:{post.Id}:{user.UserId}", ct: ct);
        return Result.Success();
    }
}

internal sealed class CommentPostHandler(IWallStore store, INotifier notifier, ISchoolScope scope, ICurrentUser user, TimeProvider clock)
    : ICommandHandler<CommentPostCommand, Result>
{
    public async ValueTask<Result> Handle(CommentPostCommand command, CancellationToken ct)
    {
        var post = await store.GetAsync(scope.SchoolId, command.Id, ct);
        if (post is null) return Result.Failure(WallErrors.NotFound);
        var content = WallRules.Normalize(command.Content, 1000);
        if (content is null) return Result.Failure(WallErrors.CommentInvalid);
        await store.AddCommentAsync(post.Id, user.UserId, content, clock.GetUtcNow(), ct);
        await notifier.NotifyAsync(scope.SchoolId, [post.AuthorId], NotificationType.WallComment,
            new Dictionary<string, string> { ["postId"] = post.Id.ToString() }, ct: ct);
        return Result.Success();
    }
}

/// <summary>Image formats accepted for uploads, detected from the content (never from the name).</summary>
internal static class ImageTypes
{
    public static string? Detect(ReadOnlySpan<byte> head)
    {
        if (head.StartsWith((byte[])[0x89, 0x50, 0x4E, 0x47])) return "image/png";
        if (head.StartsWith((byte[])[0xFF, 0xD8, 0xFF])) return "image/jpeg";
        if (head.Length >= 12 && head[..4].SequenceEqual("RIFF"u8) && head[8..12].SequenceEqual("WEBP"u8)) return "image/webp";
        return null;
    }
}
