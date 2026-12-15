using AzuliaWhiteLabel.Api.Access;
using AzuliaWhiteLabel.Api.Http;
using AzuliaWhiteLabel.Application.Members;
using AzuliaWhiteLabel.Domain.Access;
using Mediator;

namespace AzuliaWhiteLabel.Api.Endpoints;

internal sealed class TeamEndpoints : IEndpointGroup
{
    public void Map(IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/team/members").WithTags("Team");

        group.MapGet("/", async (ISender sender, CancellationToken ct) =>
            (await sender.Send(new ListTeamQuery(), ct)).ToHttpResult())
            .RequireSchool(Permission.ViewTeam);

        group.MapPut("/{userId:guid}/role", async (Guid userId, RoleBody body, ISender sender, CancellationToken ct) =>
            (await sender.Send(new ChangeMemberRoleCommand(userId, body.Role, body.SeesAllClasses), ct)).ToHttpResult())
            .RequireSchool(Permission.ManageTeam);

        group.MapPut("/{userId:guid}/audiences", async (Guid userId, AudiencesBody body, ISender sender, CancellationToken ct) =>
            (await sender.Send(new SetMemberAudiencesCommand(userId, body.AudienceIds), ct)).ToHttpResult())
            .RequireSchool(Permission.ManageTeam);
        group.MapPost("/{userId:guid}/deactivate", async (Guid userId, ISender sender, CancellationToken ct) =>
            (await sender.Send(new DeactivateMemberCommand(userId), ct)).ToHttpResult())
            .RequireSchool(Permission.ManageTeam);
    }

    private sealed record RoleBody(string Role, bool SeesAllClasses);

    private sealed record AudiencesBody(IReadOnlyList<Guid> AudienceIds);
}
