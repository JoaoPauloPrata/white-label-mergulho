using AzuliaWhiteLabel.Api.Access;
using AzuliaWhiteLabel.Api.Http;
using AzuliaWhiteLabel.Application.Invitations.Commands;
using AzuliaWhiteLabel.Application.Profiles;
using AzuliaWhiteLabel.Domain.Access;
using Mediator;

namespace AzuliaWhiteLabel.Api.Endpoints;

internal sealed class InvitationEndpoints : IEndpointGroup
{
    /// <summary>Rate limit of the anonymous code endpoints (guessing protection).</summary>
    public const string CodeAttemptsPolicy = "code-attempts";

    public void Map(IEndpointRouteBuilder app)
    {
        var team = app.MapGroup("/invitations").WithTags("Invitations");

        // The handler also checks ManageTeam in every school of the invitation.
        team.MapGet("/", async (ISender sender, CancellationToken ct) =>
            (await sender.Send(new ListInvitationsQuery(), ct)).ToHttpResult())
            .RequireSchool(Permission.ManageTeam);

        team.MapPost("/", async (CreateInvitationCommand command, ISender sender, CancellationToken ct) =>
            (await sender.Send(command, ct)).ToHttpResult())
            .RequireSchool(Permission.ManageTeam);

        team.MapPut("/{id:guid}", async (Guid id, InvitationBody body, ISender sender, CancellationToken ct) =>
            (await sender.Send(new UpdateInvitationCommand(id, body.FullName, body.Role, body.SchoolIds), ct)).ToHttpResult())
            .RequireSchool(Permission.ManageTeam);

        team.MapPost("/{id:guid}/code", async (Guid id, ISender sender, CancellationToken ct) =>
            (await sender.Send(new ReissueInvitationCodeCommand(id), ct)).ToHttpResult())
            .RequireSchool(Permission.ManageTeam);

        team.MapPost("/{id:guid}/cancel", async (Guid id, ISender sender, CancellationToken ct) =>
            (await sender.Send(new CancelInvitationCommand(id), ct)).ToHttpResult())
            .RequireSchool(Permission.ManageTeam);

        // Registration by the invited person (no account yet).
        var signup = app.MapGroup("/signup").WithTags("Invitations").AllowAnonymous().RequireRateLimiting(CodeAttemptsPolicy);

        signup.MapPost("/preview", async (PreviewInvitationQuery query, ISender sender, CancellationToken ct) =>
            (await sender.Send(query, ct)).ToHttpResult());

        signup.MapPost("/complete", async (CompleteInvitationCommand command, ISender sender, CancellationToken ct) =>
            (await sender.Send(command, ct)).ToHttpResult());

        // Password reset with the code handed by a manager.
        app.MapPost("/password-reset", async (RedeemPasswordResetCommand command, ISender sender, CancellationToken ct) =>
            (await sender.Send(command, ct)).ToHttpResult())
            .WithTags("Invitations").AllowAnonymous().RequireRateLimiting(CodeAttemptsPolicy);

        // A manager issues a reset code for a member of the active school.
        app.MapPost("/team/members/{userId:guid}/password-reset-code",
                async (Guid userId, ISender sender, CancellationToken ct) =>
                    (await sender.Send(new IssuePasswordResetCodeCommand(userId), ct)).ToHttpResult())
            .WithTags("Team")
            .RequireSchool(Permission.ManageTeam);

        // Own account.
        var me = app.MapGroup("/me").WithTags("Users").RequireMember().AllowWhilePasswordChangePending();

        me.MapGet("/profile", async (ISender sender, CancellationToken ct) =>
            (await sender.Send(new GetMyProfileQuery(), ct)).ToHttpResult());

        me.MapPut("/profile", async (UpdateMyProfileCommand command, ISender sender, CancellationToken ct) =>
            (await sender.Send(command, ct)).ToHttpResult());

        me.MapPost("/password", async (ChangeMyPasswordCommand command, ISender sender, CancellationToken ct) =>
            (await sender.Send(command, ct)).ToHttpResult());
    }

    private sealed record InvitationBody(string FullName, string Role, IReadOnlyList<Guid> SchoolIds);
}
