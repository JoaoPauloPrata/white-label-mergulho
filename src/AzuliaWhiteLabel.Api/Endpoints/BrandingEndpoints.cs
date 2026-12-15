using AzuliaWhiteLabel.Api.Access;
using AzuliaWhiteLabel.Api.Http;
using AzuliaWhiteLabel.Application.Branding.Commands.BrandAssets;
using AzuliaWhiteLabel.Application.Branding.Commands.UpdateBranding;
using AzuliaWhiteLabel.Domain.Branding;
using Mediator;

namespace AzuliaWhiteLabel.Api.Endpoints;

internal sealed class BrandingEndpoints : IEndpointGroup
{
    public void Map(IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/tenant").WithTags("Branding");

        // Logo, favicon and login image are shown before login. The URL carries the branding version, so the
        // response can be cached for long; a new upload changes the URL.
        group.MapGet("/assets/{asset}", async Task<IResult> (string asset, HttpContext http, ISender sender, CancellationToken ct) =>
        {
            var result = await sender.Send(new GetBrandAssetQuery(asset), ct);
            if (result.IsFailure) return new ErrorHttpResult(result.Error);

            http.Response.Headers.CacheControl = "public, max-age=31536000, immutable";
            http.Response.Headers["X-Content-Type-Options"] = "nosniff";
            return TypedResults.Stream(result.Value.Content, result.Value.ContentType);
        }).AllowAnonymous();

        group.MapPut("/branding", async (UpdateBrandingCommand command, ISender sender, CancellationToken ct) =>
            (await sender.Send(command, ct)).ToHttpResult())
            .RequireTenantAdmin();

        group.MapPut("/branding/assets/{asset}", async (string asset, IFormFile file, ISender sender, CancellationToken ct) =>
        {
            await using var content = file.OpenReadStream();
            return (await sender.Send(new UploadBrandAssetCommand(asset, content, file.Length), ct)).ToHttpResult();
        })
            .RequireTenantAdmin()
            .DisableAntiforgery() // bearer token API: no cookie, so no CSRF
            .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(6 * 1024 * 1024));

        group.MapDelete("/branding/assets/{asset}", async (string asset, ISender sender, CancellationToken ct) =>
            (await sender.Send(new RemoveBrandAssetCommand(asset), ct)).ToHttpResult())
            .RequireTenantAdmin();
    }
}
