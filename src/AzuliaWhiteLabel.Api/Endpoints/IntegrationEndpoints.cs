using AzuliaWhiteLabel.Api.Access;
using AzuliaWhiteLabel.Api.Http;
using AzuliaWhiteLabel.Application.Integrations;
using AzuliaWhiteLabel.Domain.Access;
using Mediator;

namespace AzuliaWhiteLabel.Api.Endpoints;

/// <summary>Integration of the active school with its management system (tasks 120–125).</summary>
internal sealed class IntegrationEndpoints : IEndpointGroup
{
    public void Map(IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/school/integration").WithTags("Integrations").RequireSchool(Permission.ManageIntegrations);

        group.MapGet("/vendors", async (ISender s, CancellationToken ct) => (await s.Send(new ListVendorsQuery(), ct)).ToHttpResult());
        group.MapGet("/", async (ISender s, CancellationToken ct) => (await s.Send(new GetSchoolIntegrationQuery(), ct)).ToHttpResult());
        group.MapPut("/vendor", async (SelectVendorCommand c, ISender s, CancellationToken ct) => (await s.Send(c, ct)).ToHttpResult());
        group.MapPut("/credential", async (SaveCredentialCommand c, ISender s, CancellationToken ct) => (await s.Send(c, ct)).ToHttpResult());
        group.MapPost("/test", async (ISender s, CancellationToken ct) => (await s.Send(new TestConnectionCommand(), ct)).ToHttpResult());
        group.MapGet("/categories", async (ISender s, CancellationToken ct) =>
            (await s.Send(new ListVendorCategoriesQuery(), ct)).ToHttpResult());
        group.MapPut("/settings", async (UpdateIntegrationSettingsCommand c, ISender s, CancellationToken ct) =>
            (await s.Send(c, ct)).ToHttpResult());
        // The run goes on in the background: the id comes back at once and the screen follows it.
        group.MapPost("/runs", async (RunReconciliationCommand c, ISender s, CancellationToken ct) =>
        {
            var started = await s.Send(c, ct);
            return started.IsSuccess ? Results.Ok(new { id = started.Value }) : started.ToHttpResult();
        });
        group.MapGet("/runs/{runId:guid}", async (Guid runId, ISender s, CancellationToken ct) =>
            (await s.Send(new GetIntegrationRunQuery(runId), ct)).ToHttpResult());
        group.MapPost("/resume", async (ISender s, CancellationToken ct) => (await s.Send(new ResumeIntegrationCommand(), ct)).ToHttpResult());
        group.MapDelete("/", async (ISender s, CancellationToken ct) => (await s.Send(new RemoveIntegrationCommand(), ct)).ToHttpResult());
    }
}
