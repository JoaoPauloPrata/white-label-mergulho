using AzuliaWhiteLabel.Application.Common.Interfaces;
using AzuliaWhiteLabel.Application.Invitations.Commands;
using AzuliaWhiteLabel.Domain.Access;
using AzuliaWhiteLabel.Domain.Common;
using AzuliaWhiteLabel.Domain.Members;
using Mediator;

namespace AzuliaWhiteLabel.Application.Members;

public interface ITeamQueries
{
    /// <summary>Members of the school (active and inactive). Contact data only when <paramref name="withContact"/>.</summary>
    Task<IReadOnlyList<TeamMemberDto>> ListAsync(Guid schoolId, bool withContact, CancellationToken ct);

    /// <summary>Replaces the audiences the member serves in the school. False when the member is not in it.</summary>
    Task<bool> SetAudiencesAsync(Guid schoolId, Guid userId, IReadOnlyList<Guid> audienceIds, CancellationToken ct);

    Task<int> CountAudiencesAsync(IReadOnlyList<Guid> audienceIds, CancellationToken ct);
}

/// <param name="Role">camelCase school role.</param>
/// <param name="Email">Null for who cannot manage the team (personal data, SEG-07).</param>
public sealed record TeamMemberDto(
    Guid UserId, string FullName, string Role, bool SeesAllClasses, bool IsActive, string? Email, string? Phone)
{
    /// <summary>Audiences the member serves (task 090).</summary>
    public IReadOnlyList<Guid> AudienceIds { get; init; } = [];
}

/// <summary>Members of the active school (task 090).</summary>
public sealed record ListTeamQuery : IQuery<Result<IReadOnlyList<TeamMemberDto>>>;

/// <summary>Changes the role of a member in the active school.</summary>
public sealed record ChangeMemberRoleCommand(Guid UserId, string Role, bool SeesAllClasses) : ICommand<Result>;

/// <summary>Sets the audiences the member serves in the active school.</summary>
public sealed record SetMemberAudiencesCommand(Guid UserId, IReadOnlyList<Guid> AudienceIds) : ICommand<Result>;

internal sealed class SetMemberAudiencesHandler(ITeamQueries team, ISchoolScope scope) : ICommandHandler<SetMemberAudiencesCommand, Result>
{
    public async ValueTask<Result> Handle(SetMemberAudiencesCommand command, CancellationToken ct)
    {
        var ids = (command.AudienceIds ?? []).Distinct().ToList();
        if (ids.Count > 50 || await team.CountAudiencesAsync(ids, ct) != ids.Count) return Result.Failure(GeneralErrors.ValidationFailed);
        return await team.SetAudiencesAsync(scope.SchoolId, command.UserId, ids, ct) ? Result.Success() : Result.Failure(MemberErrors.NotInSchool);
    }
}

/// <summary>Removes the member from the active school, keeping the record (authorship of past data).</summary>
public sealed record DeactivateMemberCommand(Guid UserId) : ICommand<Result>;

internal sealed class ListTeamHandler(ITeamQueries queries, ISchoolScope scope)
    : IQueryHandler<ListTeamQuery, Result<IReadOnlyList<TeamMemberDto>>>
{
    public async ValueTask<Result<IReadOnlyList<TeamMemberDto>>> Handle(ListTeamQuery query, CancellationToken ct)
        => Result.Success(await queries.ListAsync(scope.SchoolId, scope.Has(Permission.ManageTeam), ct));
}

internal sealed class ChangeMemberRoleHandler(
    ITenantMemberRepository members, ISchoolScope scope, ICurrentUser currentUser, IAccessCacheInvalidator cache,
    TimeProvider clock) : ICommandHandler<ChangeMemberRoleCommand, Result>
{
    public async ValueTask<Result> Handle(ChangeMemberRoleCommand command, CancellationToken ct)
    {
        if (command.UserId == currentUser.UserId) return Result.Failure(MemberErrors.CannotChangeOwnAccess);
        if (!InvitationGuard.TryParseRole(command.Role, out var role)) return Result.Failure(GeneralErrors.ValidationFailed);
        if (role == SchoolRole.Licensee && scope.Role is not (Role.TenantAdmin or Role.PlatformAdmin))
            return Result.Failure(AccessErrors.PermissionDenied);

        var member = await members.GetAsync(command.UserId, ct);
        if (member is null) return Result.Failure(MemberErrors.NotInSchool);

        var changed = member.ChangeSchoolRole(scope.SchoolId, role, command.SeesAllClasses, clock.GetUtcNow());
        if (changed.IsFailure) return changed;

        await members.UpdateAsync(member, ct);
        cache.Invalidate();
        return Result.Success();
    }
}

internal sealed class DeactivateMemberHandler(
    ITenantMemberRepository members, ISchoolScope scope, ICurrentUser currentUser, IAccessCacheInvalidator cache,
    TimeProvider clock) : ICommandHandler<DeactivateMemberCommand, Result>
{
    public async ValueTask<Result> Handle(DeactivateMemberCommand command, CancellationToken ct)
    {
        if (command.UserId == currentUser.UserId) return Result.Failure(MemberErrors.CannotChangeOwnAccess);

        var member = await members.GetAsync(command.UserId, ct);
        if (member is null) return Result.Failure(MemberErrors.NotInSchool);

        var left = member.LeaveSchool(scope.SchoolId, clock.GetUtcNow());
        if (left.IsFailure) return left;

        await members.UpdateAsync(member, ct);
        cache.Invalidate();
        return Result.Success();
    }
}
