using System.Text.Json;
using AzuliaWhiteLabel.Application.Access;
using AzuliaWhiteLabel.Application.Common.Interfaces;
using AzuliaWhiteLabel.Application.Members;
using AzuliaWhiteLabel.Application.Profiles;
using AzuliaWhiteLabel.Domain.Access;
using AzuliaWhiteLabel.Domain.Common;
using AzuliaWhiteLabel.Domain.Invitations;
using Mediator;

namespace AzuliaWhiteLabel.Application.Invitations.Commands;

/// <summary>Pre-registration of a staff member in one or more schools (task 022).</summary>
/// <param name="Role">"manager", "coordinator", "teacher" or "licensee".</param>
public sealed record CreateInvitationCommand(string Email, string FullName, string Role, IReadOnlyList<Guid> SchoolIds)
    : ICommand<Result<InvitationCodeDto>>;

public sealed record UpdateInvitationCommand(Guid Id, string FullName, string Role, IReadOnlyList<Guid> SchoolIds)
    : ICommand<Result>;

/// <summary>New code (the old one stops working) and 14 more days. "Copy the code" of the Azulia, without storing it.</summary>
public sealed record ReissueInvitationCodeCommand(Guid Id) : ICommand<Result<InvitationCodeDto>>;

public sealed record CancelInvitationCommand(Guid Id) : ICommand<Result>;

public sealed record ListInvitationsQuery : IQuery<Result<IReadOnlyList<InvitationDto>>>;

/// <summary>
/// Who may invite to which schools. A role reaches only schools where it has <see cref="Permission.ManageTeam"/>;
/// only admins invite licensees.
/// </summary>
internal sealed class InvitationGuard(IAccessQueries access, ICurrentUser currentUser)
{
    public async Task<Result> CheckAsync(SchoolRole role, IReadOnlyCollection<Guid> schoolIds, CancellationToken ct)
    {
        var userAccess = await access.GetUserAccessAsync(currentUser.UserId, ct);
        if (role == SchoolRole.Licensee && !userAccess.IsAdmin)
            return Result.Failure(AccessErrors.PermissionDenied);

        foreach (var schoolId in schoolIds)
        {
            var school = userAccess.ForSchool(schoolId);
            if (school is null || !school.IsActive) return Result.Failure(AccessErrors.SchoolForbidden);
            if (!RolePermissions.Has(school.Role, Permission.ManageTeam)) return Result.Failure(AccessErrors.PermissionDenied);
        }

        return Result.Success();
    }

    public async Task<IReadOnlyList<Guid>> ManageableSchoolsAsync(CancellationToken ct)
        => (await access.GetUserAccessAsync(currentUser.UserId, ct)).Schools
            .Where(s => s.IsActive && RolePermissions.Has(s.Role, Permission.ManageTeam))
            .Select(s => s.SchoolId)
            .ToList();

    public static bool TryParseRole(string value, out SchoolRole role)
    {
        foreach (var candidate in Enum.GetValues<SchoolRole>())
        {
            if (JsonNamingPolicy.CamelCase.ConvertName(candidate.ToString()) == value) { role = candidate; return true; }
        }
        role = default;
        return false;
    }
}

internal sealed class CreateInvitationHandler(
    IInvitationRepository invitations, IProfileRepository profiles, ITenantMemberRepository members,
    InvitationGuard guard, ITenantContext tenant, ICurrentUser currentUser, TimeProvider clock)
    : ICommandHandler<CreateInvitationCommand, Result<InvitationCodeDto>>
{
    public async ValueTask<Result<InvitationCodeDto>> Handle(CreateInvitationCommand command, CancellationToken ct)
    {
        var email = EmailAddress.Create(command.Email);
        if (email.IsFailure) return Result.Failure<InvitationCodeDto>(email.Error);
        if (!InvitationGuard.TryParseRole(command.Role, out var role))
            return Result.Failure<InvitationCodeDto>(GeneralErrors.ValidationFailed);

        var allowed = await guard.CheckAsync(role, command.SchoolIds, ct);
        if (allowed.IsFailure) return Result.Failure<InvitationCodeDto>(allowed.Error);

        if (await invitations.GetPendingByEmailAsync(email.Value, ct) is not null)
            return Result.Failure<InvitationCodeDto>(InvitationErrors.AlreadyPending);

        // Someone already active in one of the schools is managed on the team screen, not invited again.
        if (await profiles.FindUserIdByEmailAsync(email.Value, ct) is { } existingUser
            && await members.GetAsync(existingUser, ct) is { } member
            && member.Schools.Any(s => s.IsActive && command.SchoolIds.Contains(s.SchoolId)))
            return Result.Failure<InvitationCodeDto>(InvitationErrors.AlreadyMember);

        var created = Invitation.Create(tenant.TenantId, email.Value, command.FullName, role, command.SchoolIds,
            currentUser.UserId, clock.GetUtcNow());
        if (created.IsFailure) return Result.Failure<InvitationCodeDto>(created.Error);

        var (invitation, code) = created.Value;
        await invitations.AddAsync(invitation, ct);
        return Result.Success(new InvitationCodeDto(invitation.Id, code, invitation.ExpiresAt));
    }
}

internal sealed class UpdateInvitationHandler(IInvitationRepository invitations, InvitationGuard guard, TimeProvider clock)
    : ICommandHandler<UpdateInvitationCommand, Result>
{
    public async ValueTask<Result> Handle(UpdateInvitationCommand command, CancellationToken ct)
    {
        var invitation = await invitations.GetAsync(command.Id, ct);
        if (invitation is null) return Result.Failure(InvitationErrors.NotFound);
        if (!InvitationGuard.TryParseRole(command.Role, out var role)) return Result.Failure(GeneralErrors.ValidationFailed);

        // Must manage the schools it had and the ones it will have.
        var allowed = await guard.CheckAsync(role, invitation.SchoolIds.Union(command.SchoolIds).ToList(), ct);
        if (allowed.IsFailure) return allowed;

        var updated = invitation.Update(command.FullName, role, command.SchoolIds, clock.GetUtcNow());
        if (updated.IsFailure) return updated;

        await invitations.UpdateAsync(invitation, ct);
        return Result.Success();
    }
}

internal sealed class ReissueInvitationCodeHandler(IInvitationRepository invitations, InvitationGuard guard, TimeProvider clock)
    : ICommandHandler<ReissueInvitationCodeCommand, Result<InvitationCodeDto>>
{
    public async ValueTask<Result<InvitationCodeDto>> Handle(ReissueInvitationCodeCommand command, CancellationToken ct)
    {
        var invitation = await invitations.GetAsync(command.Id, ct);
        if (invitation is null) return Result.Failure<InvitationCodeDto>(InvitationErrors.NotFound);

        var allowed = await guard.CheckAsync(invitation.Role, invitation.SchoolIds, ct);
        if (allowed.IsFailure) return Result.Failure<InvitationCodeDto>(allowed.Error);

        var code = invitation.ReissueCode(clock.GetUtcNow());
        if (code.IsFailure) return Result.Failure<InvitationCodeDto>(code.Error);

        await invitations.UpdateAsync(invitation, ct);
        return Result.Success(new InvitationCodeDto(invitation.Id, code.Value, invitation.ExpiresAt));
    }
}

internal sealed class CancelInvitationHandler(IInvitationRepository invitations, InvitationGuard guard, TimeProvider clock)
    : ICommandHandler<CancelInvitationCommand, Result>
{
    public async ValueTask<Result> Handle(CancelInvitationCommand command, CancellationToken ct)
    {
        var invitation = await invitations.GetAsync(command.Id, ct);
        if (invitation is null) return Result.Failure(InvitationErrors.NotFound);

        var allowed = await guard.CheckAsync(invitation.Role, invitation.SchoolIds, ct);
        if (allowed.IsFailure) return allowed;

        var cancelled = invitation.Cancel(clock.GetUtcNow());
        if (cancelled.IsFailure) return cancelled;

        await invitations.UpdateAsync(invitation, ct);
        return Result.Success();
    }
}

internal sealed class ListInvitationsHandler(IInvitationQueries queries, InvitationGuard guard)
    : IQueryHandler<ListInvitationsQuery, Result<IReadOnlyList<InvitationDto>>>
{
    public async ValueTask<Result<IReadOnlyList<InvitationDto>>> Handle(ListInvitationsQuery query, CancellationToken ct)
        => Result.Success(await queries.ListPendingAsync(await guard.ManageableSchoolsAsync(ct), ct));
}
