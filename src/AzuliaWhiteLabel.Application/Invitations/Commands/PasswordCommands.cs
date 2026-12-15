using AzuliaWhiteLabel.Application.Access;
using AzuliaWhiteLabel.Application.Common.Interfaces;
using AzuliaWhiteLabel.Application.Members;
using AzuliaWhiteLabel.Application.Profiles;
using AzuliaWhiteLabel.Domain.Access;
using AzuliaWhiteLabel.Domain.Common;
using AzuliaWhiteLabel.Domain.Invitations;
using AzuliaWhiteLabel.Domain.Members;
using AzuliaWhiteLabel.Domain.Profiles;
using Mediator;

namespace AzuliaWhiteLabel.Application.Invitations.Commands;

/// <summary>A manager issues a reset code for a member of the active school (task 023).</summary>
public sealed record IssuePasswordResetCodeCommand(Guid UserId) : ICommand<Result<PasswordResetCodeDto>>;

/// <summary>Anonymous: e-mail + code + new password. The code is used once.</summary>
public sealed record RedeemPasswordResetCommand(string Email, string Code, string NewPassword) : ICommand<Result>;

/// <summary>The signed-in user changes the own password (also clears a pending forced change).</summary>
public sealed record ChangeMyPasswordCommand(string CurrentPassword, string NewPassword) : ICommand<Result>;

internal sealed class IssuePasswordResetCodeHandler(
    IPasswordResetRepository codes, ITenantMemberRepository members, IAccessQueries access, ISchoolScope scope,
    ICurrentUser currentUser, ITenantContext tenant, TimeProvider clock)
    : ICommandHandler<IssuePasswordResetCodeCommand, Result<PasswordResetCodeDto>>
{
    public async ValueTask<Result<PasswordResetCodeDto>> Handle(IssuePasswordResetCodeCommand command, CancellationToken ct)
    {
        if (command.UserId == currentUser.UserId)
            return Result.Failure<PasswordResetCodeDto>(MemberErrors.CannotChangeOwnAccess);

        var member = await members.GetAsync(command.UserId, ct);
        if (member is null || !member.Schools.Any(s => s.SchoolId == scope.SchoolId && s.IsActive))
            return Result.Failure<PasswordResetCodeDto>(MemberErrors.NotInSchool);

        // Only admins reset admins (a manager must not take over the account of who is above).
        var target = await access.GetUserAccessAsync(command.UserId, ct);
        if (target.IsAdmin && scope.Role is not (Role.TenantAdmin or Role.PlatformAdmin))
            return Result.Failure<PasswordResetCodeDto>(PasswordResetErrors.CannotResetAdmin);

        var (code, plain) = PasswordResetCode.Issue(tenant.TenantId, command.UserId, currentUser.UserId, clock.GetUtcNow());
        await codes.AddAsync(code, ct);
        return Result.Success(new PasswordResetCodeDto(plain, code.ExpiresAt));
    }
}

internal sealed class RedeemPasswordResetHandler(
    IPasswordResetRepository codes, IProfileRepository profiles, IIdentityProvider identity, TimeProvider clock)
    : ICommandHandler<RedeemPasswordResetCommand, Result>
{
    public async ValueTask<Result> Handle(RedeemPasswordResetCommand command, CancellationToken ct)
    {
        var password = PasswordPolicy.Check(command.NewPassword);
        if (password.IsFailure) return password;

        var email = EmailAddress.Create(command.Email);
        if (email.IsFailure) return Result.Failure(PasswordResetErrors.InvalidCode);

        var now = clock.GetUtcNow();
        var userId = await profiles.FindUserIdByEmailAsync(email.Value, ct);
        if (userId is null) return Result.Failure(PasswordResetErrors.InvalidCode);

        var code = (await codes.GetOpenAsync(userId.Value, now, ct)).FirstOrDefault(c => c.Use(command.Code, now).IsSuccess);
        if (code is null) return Result.Failure(PasswordResetErrors.InvalidCode);

        await codes.UpdateAsync(code, ct);
        await identity.SetPasswordAsync(userId.Value, command.NewPassword, ct);

        var profile = await profiles.GetAsync(userId.Value, ct);
        if (profile is { MustChangePassword: true })
        {
            profile.PasswordChanged(now);
            await profiles.UpdateAsync(profile, ct);
        }
        return Result.Success();
    }
}

internal sealed class ChangeMyPasswordHandler(
    IProfileRepository profiles, IIdentityProvider identity, ICurrentUser currentUser, TimeProvider clock)
    : ICommandHandler<ChangeMyPasswordCommand, Result>
{
    public async ValueTask<Result> Handle(ChangeMyPasswordCommand command, CancellationToken ct)
    {
        var password = PasswordPolicy.Check(command.NewPassword);
        if (password.IsFailure) return password;

        var email = EmailAddress.Create(currentUser.Email);
        if (email.IsFailure
            || await identity.VerifyPasswordAsync(email.Value, command.CurrentPassword, ct) != currentUser.UserId)
            return Result.Failure(PasswordResetErrors.CurrentPasswordWrong);

        await identity.SetPasswordAsync(currentUser.UserId, command.NewPassword, ct);

        var profile = await profiles.GetAsync(currentUser.UserId, ct);
        if (profile is { MustChangePassword: true })
        {
            profile.PasswordChanged(clock.GetUtcNow());
            await profiles.UpdateAsync(profile, ct);
        }
        return Result.Success();
    }
}
