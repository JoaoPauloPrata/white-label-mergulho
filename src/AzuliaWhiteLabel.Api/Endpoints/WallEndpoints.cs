using AzuliaWhiteLabel.Api.Access;
using AzuliaWhiteLabel.Api.Http;
using AzuliaWhiteLabel.Application.Common.Interfaces;
using AzuliaWhiteLabel.Application.Wall;
using AzuliaWhiteLabel.Domain.Access;
using Mediator;

namespace AzuliaWhiteLabel.Api.Endpoints;

/// <summary>Wall of the active school (task 091) and the signed private file links.</summary>
internal sealed class WallEndpoints : IEndpointGroup
{
    public void Map(IEndpointRouteBuilder app)
    {
        var wall = app.MapGroup("/wall").WithTags("Wall");
        wall.MapGet("/", async (DateOnly? month, ISender s, CancellationToken ct) =>
            (await s.Send(new ListWallQuery(month ?? DateOnly.FromDateTime(DateTime.UtcNow)), ct)).ToHttpResult())
            .RequireSchool(Permission.ViewWall);
        wall.MapPost("/", async Task<IResult> (HttpRequest request, ISender s, CancellationToken ct) =>
        {
            if (!request.HasFormContentType)
                return new ErrorHttpResult(WallErrors.ContentInvalid);
            var form = await request.ReadFormAsync(ct);
            var image = form.Files.GetFile("image");
            await using var stream = image?.OpenReadStream();
            return (await s.Send(new PublishPostCommand(form["content"].ToString(), stream, image?.Length ?? 0), ct))
                .ToCreatedResult(id => $"/api/wall/{id}");
        }).RequireSchool(Permission.PublishPosts).DisableAntiforgery()
          .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(6 * 1024 * 1024));
        wall.MapPut("/{id:guid}", async (Guid id, ContentBody b, ISender s, CancellationToken ct) =>
            (await s.Send(new EditPostCommand(id, b.Content), ct)).ToHttpResult()).RequireSchool(Permission.ViewWall);
        wall.MapDelete("/{id:guid}", async (Guid id, ISender s, CancellationToken ct) =>
            (await s.Send(new DeletePostCommand(id), ct)).ToHttpResult()).RequireSchool(Permission.ViewWall);
        wall.MapPost("/{id:guid}/like", async (Guid id, ISender s, CancellationToken ct) =>
            (await s.Send(new ToggleLikeCommand(id), ct)).ToHttpResult()).RequireSchool(Permission.ViewWall);
        wall.MapPost("/{id:guid}/comments", async (Guid id, ContentBody b, ISender s, CancellationToken ct) =>
            (await s.Send(new CommentPostCommand(id, b.Content), ct)).ToHttpResult()).RequireSchool(Permission.ViewWall);

        // Signed temporary link: only opens on the host of the tenant that owns the file (path prefix).
        app.MapGet("/files/{token}", async Task<IResult> (string token, IFileLinks links, IFileStorage storage,
            ITenantContext tenant, HttpContext http, CancellationToken ct) =>
        {
            var path = links.Read(token);
            if (path is null || !path.StartsWith($"{tenant.TenantId}/", StringComparison.Ordinal)) return TypedResults.NotFound();
            var file = await storage.OpenAsync(path, ct);
            if (file is null) return TypedResults.NotFound();
            http.Response.Headers.CacheControl = "private, max-age=300";
            http.Response.Headers["X-Content-Type-Options"] = "nosniff";
            return TypedResults.Stream(file.Content, file.ContentType);
        }).WithTags("Files").AllowAnonymous();
    }

    private sealed record ContentBody(string Content);
}
