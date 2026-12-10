using AzuliaWhiteLabel.Api.Http;
using AzuliaWhiteLabel.Application.Users.Queries.GetCurrentUser;
using Mediator;

namespace AzuliaWhiteLabel.Api.Endpoints;

internal sealed class UserEndpoints : IEndpointGroup
{
    public void Map(IEndpointRouteBuilder app)
    {
        // Used by the frontend right after login: 403 here means the account has no access to this host.
        app.MapGet("/me", async (ISender sender, CancellationToken ct) =>
            (await sender.Send(new GetCurrentUserQuery(), ct)).ToHttpResult())
            .WithTags("Users");
    }
}
