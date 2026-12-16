using AzuliaWhiteLabel.Api.Http;
using AzuliaWhiteLabel.Application.Tenants.Queries.GetCurrentTenant;
using Mediator;

namespace AzuliaWhiteLabel.Api.Endpoints;

internal sealed class TenantEndpoints : IEndpointGroup
{
    public void Map(IEndpointRouteBuilder app)
    {
        // Anonymous: the frontend needs it before login (e.g. the login screen of the client).
        var group = app.MapGroup("/tenant").WithTags("Tenant").AllowAnonymous();

        // The tenant of the request host; the frontend uses it to know which client it is serving.
        group.MapGet("/", async (ISender sender, CancellationToken ct) =>
            (await sender.Send(new GetCurrentTenantQuery(), ct)).ToHttpResult());
    }
}
