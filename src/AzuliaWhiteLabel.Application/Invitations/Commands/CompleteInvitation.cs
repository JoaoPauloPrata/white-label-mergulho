using System.Text.Json;
using AzuliaWhiteLabel.Application.Common.Interfaces;
using AzuliaWhiteLabel.Application.Members;
using AzuliaWhiteLabel.Application.Notifications;
using AzuliaWhiteLabel.Domain.Notifications;
using AzuliaWhiteLabel.Application.Profiles;
using AzuliaWhiteLabel.Domain.Common;
using AzuliaWhiteLabel.Domain.Invitations;
using AzuliaWhiteLabel.Domain.Members;
using AzuliaWhiteLabel.Domain.Profiles;
using Mediator;

namespace AzuliaWhiteLabel.Application.Invitations.Commands;

/// <summary>Step 1 of the registration (anonymous): e-mail and code are checked before any personal data.</summary>
public sealed record PreviewInvitationQuery(string Email, string Code) : IQuery<Result<InvitationPreviewDto>>;

/// <summary>
/// Step 2 (anonymous): personal data and password. Creates the account (or links an existing one after checking
/// its password), the profile and the school memberships, and consumes the invitation.
/// </summary>
public sealed record CompleteInvitationCommand(
    string Email, string Code, string FullName, string Cpf, string? Phone, DateOnly BirthDate, string Password)
    : ICommand<Result>;

internal sealed class PreviewInvitationHandler(
    IInvitationRepository invitations, IInvitationQueries queries, IProfileRepository profiles, TimeProvider clock)
    : IQueryHandler<PreviewInvitationQuery, Result<InvitationPreviewDto>>
{
    public async ValueTask<Result<InvitationPreviewDto>> Handle(PreviewInvitationQuery query, CancellationToken ct)
    {
        var email = EmailAddress.Create(query.Email);
        if (email.IsFailure) return Result.Failure<InvitationPreviewDto>(InvitationErrors.InvalidCode);

        var invitation = await invitations.GetPendingByEmailAsync(email.Value, ct);
        if (invitation is null || !invitation.Accepts(query.Code, clock.GetUtcNow()))
            return Result.Failure<InvitationPreviewDto>(InvitationErrors.InvalidCode);

        return Result.Success(new InvitationPreviewDto(
            invitation.FullName,
            JsonNamingPolicy.CamelCase.ConvertName(invitation.Role.ToString()),
            await queries.SchoolNamesAsync(invitation.SchoolIds, ct),
            HasAccount: await profiles.FindUserIdByEmailAsync(email.Value, ct) is not null));
    }
}

internal sealed class CompleteInvitationHandler(
    IInvitationRepository invitations, IProfileRepository profiles, ITenantMemberRepository members,
    IIdentityProvider identity, ITenantContext tenant, INotifier notifier, TimeProvider clock)
    : ICommandHandler<CompleteInvitationCommand, Result>
{
    public async ValueTask<Result> Handle(CompleteInvitationCommand command, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var email = EmailAddress.Create(command.Email);
        if (email.IsFailure) return Result.Failure(InvitationErrors.InvalidCode);

        var invitation = await invitations.GetPendingByEmailAsync(email.Value, ct);
        if (invitation is null || !invitation.Accepts(command.Code, now))
            return Result.Failure(InvitationErrors.InvalidCode);

        var cpf = Cpf.Create(command.Cpf);
        if (cpf.IsFailure) return cpf;
        PhoneNumber? phone = null;
        if (!string.IsNullOrWhiteSpace(command.Phone))
        {
            var parsed = PhoneNumber.Create(command.Phone);
            if (parsed.IsFailure) return parsed;
            phone = parsed.Value;
        }
        var password = PasswordPolicy.Check(command.Password);
        if (password.IsFailure) return password;

        // Existing account (member of another client): it keeps its password, which must be the one typed.
        Guid userId;
        var createdAccount = false;
        if (await profiles.FindUserIdByEmailAsync(email.Value, ct) is not null)
        {
            if (await identity.VerifyPasswordAsync(email.Value, command.Password, ct) is not { } existing)
                return Result.Failure(InvitationErrors.ExistingAccountPasswordMismatch);
            userId = existing;
        }
        else
        {
            var created = await identity.CreateUserAsync(email.Value, command.Password, ct);
            if (created.IsFailure && created.Error == IdentityErrors.EmailTaken)
            {
                // Account made outside the invitations (e.g. by the platform): same rule as above.
                if (await identity.VerifyPasswordAsync(email.Value, command.Password, ct) is not { } existing)
                    return Result.Failure(InvitationErrors.ExistingAccountPasswordMismatch);
                userId = existing;
            }
            else if (created.IsFailure) return created;
            else
            {
                userId = created.Value;
                createdAccount = true;
            }
        }

        try
        {
            var result = await SaveAsync(invitation, userId, email.Value, command, cpf.Value, phone, now, ct);
            if (result.IsFailure && createdAccount) await identity.DeleteUserAsync(userId, CancellationToken.None);
            return result;
        }
        catch
        {
            // The database work rolls back; do not leave an account without profile and memberships behind.
            if (createdAccount) await identity.DeleteUserAsync(userId, CancellationToken.None);
            throw;
        }
    }

    private async Task<Result> SaveAsync(Invitation invitation, Guid userId, EmailAddress email,
        CompleteInvitationCommand command, Cpf cpf, PhoneNumber? phone, DateTimeOffset now, CancellationToken ct)
    {
        var profile = await profiles.GetAsync(userId, ct);
        var isNewProfile = profile is null;
        if (profile is null)
        {
            var created = Profile.Create(userId, command.FullName, now);
            if (created.IsFailure) return created;
            profile = created.Value;
        }

        var updated = profile.UpdatePersonalData(command.FullName, cpf, phone, command.BirthDate, now);
        if (updated.IsFailure) return updated;
        profile.SetEmail(email, now);
        if (isNewProfile) await profiles.AddAsync(profile, ct);
        else await profiles.UpdateAsync(profile, ct);

        var member = await members.GetAsync(userId, ct);
        var isNewMember = member is null;
        member ??= TenantMember.Create(tenant.TenantId, userId, now);
        foreach (var schoolId in invitation.SchoolIds)
        {
            // Already active there (another invitation): keep the current role.
            if (member.Schools.Any(s => s.SchoolId == schoolId && s.IsActive)) continue;
            member.JoinSchool(schoolId, invitation.Role, seesAllClasses: false, now);
        }
        if (isNewMember) await members.AddAsync(member, ct);
        else await members.UpdateAsync(member, ct);

        var completed = invitation.Complete(userId, now);
        if (completed.IsFailure) return completed;
        await invitations.UpdateAsync(invitation, ct);
        await notifier.NotifyAsync(invitation.SchoolIds[0], [invitation.InvitedBy], NotificationType.MemberJoined,
            new Dictionary<string, string> { ["name"] = profile.FullName }, ct: ct);
        return Result.Success();
    }
}
