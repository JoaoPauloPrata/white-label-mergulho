using AzuliaWhiteLabel.Api.Access;
using AzuliaWhiteLabel.Api.Http;
using AzuliaWhiteLabel.Application.Integrations;
using AzuliaWhiteLabel.Domain.Access;
using Mediator;

namespace AzuliaWhiteLabel.Api.Endpoints;

/// <summary>Integration of the active school with its management system (tasks 120, 121).</summary>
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
        group.MapPut("/settings", async (UpdateIntegrationSettingsCommand c, ISender s, CancellationToken ct) =>
            (await s.Send(c, ct)).ToHttpResult());
        group.MapPost("/runs", async (RunReconciliationCommand c, ISender s, CancellationToken ct) => (await s.Send(c, ct)).ToHttpResult());
        group.MapPost("/resume", async (ISender s, CancellationToken ct) => (await s.Send(new ResumeIntegrationCommand(), ct)).ToHttpResult());
        group.MapDelete("/", async (ISender s, CancellationToken ct) => (await s.Send(new RemoveIntegrationCommand(), ct)).ToHttpResult());
    }
}
