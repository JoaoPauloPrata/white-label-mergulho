using AzuliaWhiteLabel.Api.Access;
using AzuliaWhiteLabel.Api.Http;
using AzuliaWhiteLabel.Application.Dashboard;
using AzuliaWhiteLabel.Domain.Access;
using Mediator;

namespace AzuliaWhiteLabel.Api.Endpoints;

/// <summary>Dashboards by role (tasks 100–104).</summary>
internal sealed class DashboardEndpoints : IEndpointGroup
{
    public void Map(IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/dashboard").WithTags("Dashboard");
        group.MapGet("/school", async (DateOnly from, DateOnly to, ISender s, CancellationToken ct) =>
            (await s.Send(new GetSchoolDashboardQuery(from, to), ct)).ToHttpResult()).RequireSchool(Permission.ViewDashboard);
        group.MapGet("/network", async (DateOnly from, DateOnly to, ISender s, CancellationToken ct) =>
            (await s.Send(new GetNetworkDashboardQuery(from, to), ct)).ToHttpResult()).RequireTenantAdmin();
    }
}
