using AzuliaWhiteLabel.Api.Http;
using AzuliaWhiteLabel.Api.Tenancy;
using AzuliaWhiteLabel.Application.Diagnostics.Commands.RunDatabaseRoundTrip;
using Mediator;

namespace AzuliaWhiteLabel.Api.Endpoints;

internal sealed class DiagnosticsEndpoints : IEndpointGroup
{
    public void Map(IEndpointRouteBuilder app)
    {
        // Exposes server internals: development only.
        if (!app.ServiceProvider.GetRequiredService<IHostEnvironment>().IsDevelopment())
            return;

        var group = app.MapGroup("/diagnostics").WithTags("Diagnostics").AllowWithoutTenant().AllowAnonymous();

        group.MapPost("/database-round-trip", async (ISender sender, CancellationToken ct) =>
            (await sender.Send(new RunDatabaseRoundTripCommand(), ct)).ToHttpResult());
    }
}
