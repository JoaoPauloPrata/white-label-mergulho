using AzuliaWhiteLabel.Api.Access;
using AzuliaWhiteLabel.Api.Http;
using AzuliaWhiteLabel.Application.Schools.Commands.SaveSchool;
using AzuliaWhiteLabel.Application.Schools.Commands.SetSchoolStatus;
using AzuliaWhiteLabel.Application.Schools.Queries;
using Mediator;

namespace AzuliaWhiteLabel.Api.Endpoints;

internal sealed class SchoolEndpoints : IEndpointGroup
{
    public void Map(IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/schools").WithTags("Schools");

        // The active school (X-School-Id), for any role in it.
        group.MapGet("/current", async (ISender sender, CancellationToken ct) =>
            (await sender.Send(new GetCurrentSchoolQuery(), ct)).ToHttpResult())
            .RequireSchool();

        group.MapGet("/", async (string? search, ISender sender, CancellationToken ct) =>
            (await sender.Send(new ListSchoolsQuery(search), ct)).ToHttpResult())
            .RequireTenantAdmin();

        group.MapPost("/", async (CreateSchoolCommand command, ISender sender, CancellationToken ct) =>
            (await sender.Send(command, ct)).ToCreatedResult(id => $"/api/schools/{id}"))
            .RequireTenantAdmin();

        group.MapPut("/{id:guid}", async (Guid id, SchoolDetailsRequest body, ISender sender, CancellationToken ct) =>
            (await sender.Send(new UpdateSchoolCommand(id, body.Name, body.City, body.State, body.ZipCode), ct))
            .ToHttpResult())
            .RequireTenantAdmin();

        group.MapPost("/{id:guid}/pause", async (Guid id, ISender sender, CancellationToken ct) =>
            (await sender.Send(new SetSchoolStatusCommand(id, Paused: true), ct)).ToHttpResult())
            .RequireTenantAdmin();

        group.MapPost("/{id:guid}/resume", async (Guid id, ISender sender, CancellationToken ct) =>
            (await sender.Send(new SetSchoolStatusCommand(id, Paused: false), ct)).ToHttpResult())
            .RequireTenantAdmin();
    }

    private sealed record SchoolDetailsRequest(string Name, string? City, string? State, string? ZipCode);
}
