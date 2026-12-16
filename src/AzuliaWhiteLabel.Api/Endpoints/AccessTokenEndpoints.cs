using AzuliaWhiteLabel.Api.Access;
using AzuliaWhiteLabel.Api.Auth;
using AzuliaWhiteLabel.Api.Http;
using AzuliaWhiteLabel.Application.AccessTokens;
using AzuliaWhiteLabel.Domain.AccessTokens;
using Mediator;

namespace AzuliaWhiteLabel.Api.Endpoints;

/// <summary>
/// Personal access tokens of the signed-in user (task 151). Managed only from a session: a token cannot create,
/// list or revoke tokens, so a leaked token cannot extend itself.
/// </summary>
internal sealed class AccessTokenEndpoints : IEndpointGroup
{
    public void Map(IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/me/tokens")
            .WithTags("AccessTokens")
            .RequireMember()
            .AddEndpointFilter(async (context, next) =>
                PersonalAccessTokenHandler.IsTokenPrincipal(context.HttpContext.User)
                    ? new ErrorHttpResult(AccessTokenErrors.SessionRequired)
                    : await next(context));

        group.MapGet("/", async (ISender sender, CancellationToken ct) =>
            (await sender.Send(new ListMyPersonalAccessTokensQuery(), ct)).ToHttpResult());

        group.MapPost("/", async (CreatePersonalAccessTokenCommand command, ISender sender, CancellationToken ct) =>
            (await sender.Send(command, ct)).ToHttpResult());

        group.MapDelete("/{id:guid}", async (Guid id, ISender sender, CancellationToken ct) =>
            (await sender.Send(new RevokePersonalAccessTokenCommand(id), ct)).ToHttpResult());
    }
}
