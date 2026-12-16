using AzuliaWhiteLabel.Api.Access;
using AzuliaWhiteLabel.Api.Http;
using AzuliaWhiteLabel.Application.Common.Interfaces;
using AzuliaWhiteLabel.Application.Content;
using AzuliaWhiteLabel.Domain.Access;
using Mediator;

namespace AzuliaWhiteLabel.Api.Endpoints;

/// <summary>
/// Content module (tasks 080, 081, 085). The library sections are for the staff (ViewLibrary / ManageLibrary); the family
/// section is also for licensees (ViewFamilyContent / ManageFamilyContent). Drafts only reach who manages.
/// </summary>
internal sealed class ContentEndpoints : IEndpointGroup
{
    public void Map(IEndpointRouteBuilder app)
    {
        foreach (var section in new[] { "library", "tools", "updates" })
            MapSection(app, section, Permission.ViewLibrary, Permission.ManageLibrary);
        MapSection(app, "family", Permission.ViewFamilyContent, Permission.ManageFamilyContent);
    }

    private static void MapSection(IEndpointRouteBuilder app, string section, Permission view, Permission manage)
    {
        var group = app.MapGroup($"/content/{section}").WithTags("Content");

        group.MapGet("/", async (string? search, ISchoolScope scope, ISender s, CancellationToken ct) =>
            (await s.Send(new ListContentQuery(section, scope.Has(manage), search), ct)).ToHttpResult()).RequireSchool(view);
        group.MapGet("/categories", async (ISender s, CancellationToken ct) =>
            (await s.Send(new ListContentCategoriesQuery(section), ct)).ToHttpResult()).RequireSchool(view);
        group.MapPost("/categories", async (NameBody b, ISender s, CancellationToken ct) =>
            (await s.Send(new AddContentCategoryCommand(section, b.Name), ct)).ToCreatedResult(id => $"/api/content/{section}/categories/{id}"))
            .RequireSchool(manage);
        group.MapDelete("/categories/{id:guid}", async (Guid id, ISender s, CancellationToken ct) =>
            (await s.Send(new DeleteContentCategoryCommand(section, id), ct)).ToHttpResult()).RequireSchool(manage);

        group.MapPost("/folders", async (ContentFolderInput b, ISender s, CancellationToken ct) =>
            (await s.Send(new SaveContentFolderCommand(section, null, b), ct)).ToCreatedResult(id => $"/api/content/{section}/folders/{id}"))
            .RequireSchool(manage);
        group.MapPut("/folders/{id:guid}", async (Guid id, ContentFolderInput b, ISender s, CancellationToken ct) =>
            ((AzuliaWhiteLabel.Domain.Common.Result)await s.Send(new SaveContentFolderCommand(section, id, b), ct)).ToHttpResult())
            .RequireSchool(manage);
        group.MapDelete("/folders/{id:guid}", async (Guid id, ISender s, CancellationToken ct) =>
            (await s.Send(new DeleteContentFolderCommand(section, id), ct)).ToHttpResult()).RequireSchool(manage);

        group.MapPost("/folders/{id:guid}/items", async Task<IResult> (Guid id, HttpRequest request, ISender s, CancellationToken ct) =>
        {
            if (!request.HasFormContentType) return new ErrorHttpResult(ContentErrors.ItemInvalid);
            var form = await request.ReadFormAsync(ct);
            var file = form.Files.GetFile("file");
            await using var stream = file?.OpenReadStream();
            return (await s.Send(new AddContentItemCommand(section, id, form["title"].ToString(), form["kind"].ToString(),
                    string.IsNullOrWhiteSpace(form["url"]) ? null : form["url"].ToString(), stream, file?.Length ?? 0,
                    form["allowDownload"] != "false"), ct))
                .ToCreatedResult(itemId => $"/api/content/{section}/items/{itemId}");
        }).RequireSchool(manage).DisableAntiforgery()
          .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(21 * 1024 * 1024));
        group.MapDelete("/items/{id:guid}", async (Guid id, ISender s, CancellationToken ct) =>
            (await s.Send(new DeleteContentItemCommand(section, id), ct)).ToHttpResult()).RequireSchool(manage);
        group.MapGet("/items/{id:guid}/link", async (Guid id, ISchoolScope scope, ISender s, CancellationToken ct) =>
            (await s.Send(new GetContentItemLinkQuery(section, id, scope.Has(manage)), ct)) is var link && link.IsSuccess
                ? Results.Ok(new { url = link.Value })
                : new ErrorHttpResult(link.Error)).RequireSchool(view);
    }

    private sealed record NameBody(string Name);
}
