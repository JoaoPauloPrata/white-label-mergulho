using AzuliaWhiteLabel.Api.Access;
using AzuliaWhiteLabel.Api.Auth;
using AzuliaWhiteLabel.Api.Http;
using AzuliaWhiteLabel.Api.Tenancy;
using AzuliaWhiteLabel.Application.Platform;
using Mediator;

namespace AzuliaWhiteLabel.Api.Endpoints;

/// <summary>
/// Console of the platform operator (tasks 016, 017). Runs without a tenant (from any host) and only for platform
/// administrators, checked in the database on every request.
/// </summary>
internal sealed class PlatformEndpoints : IEndpointGroup
{
    public void Map(IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/platform/tenants").WithTags("Platform")
            .AllowWithoutTenant()
            .RequireAuthorization(AuthenticationSetup.AuthenticatedOnlyPolicy)
            .RequirePlatformAdmin();

        group.MapGet("/", async (string? search, ISender s, CancellationToken ct) =>
            (await s.Send(new ListTenantsQuery(search), ct)).ToHttpResult());
        group.MapPost("/", async (ProvisionTenantCommand c, ISender s, CancellationToken ct) =>
            (await s.Send(c, ct)).ToHttpResult());
        group.MapPost("/{tenantId:guid}/suspend", async (Guid tenantId, ISender s, CancellationToken ct) =>
            (await s.Send(new SetTenantStatusCommand(tenantId, Suspended: true), ct)).ToHttpResult());
        group.MapPost("/{tenantId:guid}/reactivate", async (Guid tenantId, ISender s, CancellationToken ct) =>
            (await s.Send(new SetTenantStatusCommand(tenantId, Suspended: false), ct)).ToHttpResult());
    }
}
