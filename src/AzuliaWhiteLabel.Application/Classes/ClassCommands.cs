using AzuliaWhiteLabel.Application.Academics;
using AzuliaWhiteLabel.Application.Common.Interfaces;
using AzuliaWhiteLabel.Domain.Academics;
using AzuliaWhiteLabel.Domain.Access;
using AzuliaWhiteLabel.Domain.Classes;
using AzuliaWhiteLabel.Domain.Common;
using Mediator;

namespace AzuliaWhiteLabel.Application.Classes;

public sealed record ListClassGroupsQuery(bool IncludeInactive) : IQuery<Result<IReadOnlyList<ClassGroupListItemDto>>>;
public sealed record GetClassGroupQuery(Guid Id) : IQuery<Result<ClassGroupDto>>;
public sealed record ListClassStaffQuery : IQuery<Result<IReadOnlyList<StaffOptionDto>>>;

/// <summary>Creates (no id) or updates a regular class of the active school, schedules and coordinators included.</summary>
public sealed record SaveClassGroupCommand(
    Guid? Id, string Name, Guid? LevelId, Guid? TeacherId, int? Capacity, string? Location, Guid? AudienceId,
    IReadOnlyList<ScheduleDto> Schedules, IReadOnlyList<Guid> CoordinatorIds) : ICommand<Result<Guid>>;

public sealed record SetClassGroupActiveCommand(Guid Id, bool Active) : ICommand<Result>;

public sealed record RenameHoldingClassCommand(Guid Id, string Name) : ICommand<Result>;

internal sealed class ListClassGroupsHandler(IClassQueries queries)
    : IQueryHandler<ListClassGroupsQuery, Result<IReadOnlyList<ClassGroupListItemDto>>>
{
    public async ValueTask<Result<IReadOnlyList<ClassGroupListItemDto>>> Handle(ListClassGroupsQuery query, CancellationToken ct)
        => Result.Success(await queries.ListAsync(query.IncludeInactive, ct));
}

internal sealed class GetClassGroupHandler(IClassQueries queries, IClassVisibility visibility)
    : IQueryHandler<GetClassGroupQuery, Result<ClassGroupDto>>
{
    public async ValueTask<Result<ClassGroupDto>> Handle(GetClassGroupQuery query, CancellationToken ct)
    {
        if (!await visibility.CanSeeAsync(query.Id, ct)) return Result.Failure<ClassGroupDto>(ClassGroupErrors.NotFound);
        return await queries.GetAsync(query.Id, ct) is { } dto
            ? Result.Success(dto)
            : Result.Failure<ClassGroupDto>(ClassGroupErrors.NotFound);
    }
}

internal sealed class ListClassStaffHandler(IClassQueries queries)
    : IQueryHandler<ListClassStaffQuery, Result<IReadOnlyList<StaffOptionDto>>>
{
    public async ValueTask<Result<IReadOnlyList<StaffOptionDto>>> Handle(ListClassStaffQuery query, CancellationToken ct)
        => Result.Success(await queries.StaffAsync(ct));
}

internal sealed class SaveClassGroupHandler(
    IClassGroupRepository groups, IClassVisibility visibility, IClassQueries queries, ILevelRepository levels,
    IAudienceRepository audiences, ISchoolScope scope, ITenantContext tenant, TimeProvider clock)
    : ICommandHandler<SaveClassGroupCommand, Result<Guid>>
{
    public async ValueTask<Result<Guid>> Handle(SaveClassGroupCommand command, CancellationToken ct)
    {
        var staff = await queries.StaffAsync(ct);
        if (command.TeacherId is { } teacher && staff.All(s => s.UserId != teacher))
            return Result.Failure<Guid>(ClassGroupErrors.TeacherInvalid);
        if (command.CoordinatorIds.Any(c => staff.All(s => s.UserId != c || s.Role != "coordinator")))
            return Result.Failure<Guid>(ClassGroupErrors.CoordinatorInvalid);
        if (command.LevelId is { } levelId && await levels.GetAsync(levelId, ct) is null)
            return Result.Failure<Guid>(AcademicErrors.LevelNotFound);
        if (command.AudienceId is { } audienceId && await audiences.GetAsync(audienceId, ct) is null)
            return Result.Failure<Guid>(AcademicErrors.AudienceNotFound);

        var now = clock.GetUtcNow();
        var details = new ClassGroupDetails(command.Name, command.LevelId, command.TeacherId, command.Capacity,
            command.Location, command.AudienceId);
        var schedules = command.Schedules.Select(s => new ClassSchedule(s.Weekday, s.Start, s.End)).ToList();

        if (command.Id is null)
        {
            var created = ClassGroup.Create(tenant.TenantId, scope.SchoolId, details, schedules, command.CoordinatorIds, now);
            if (created.IsFailure) return Result.Failure<Guid>(created.Error);
            await groups.AddAsync(created.Value, ct);
            return Result.Success(created.Value.Id);
        }

        var group = await groups.GetAsync(command.Id.Value, ct);
        if (group is null || group.SchoolId != scope.SchoolId || !await visibility.CanSeeAsync(group.Id, ct))
            return Result.Failure<Guid>(ClassGroupErrors.NotFound);

        var updated = group.Update(details, schedules, command.CoordinatorIds, now);
        if (updated.IsFailure) return Result.Failure<Guid>(updated.Error);
        await groups.UpdateAsync(group, ct);
        return Result.Success(group.Id);
    }
}

internal sealed class SetClassGroupActiveHandler(
    IClassGroupRepository groups, IClassVisibility visibility, ISchoolScope scope, TimeProvider clock)
    : ICommandHandler<SetClassGroupActiveCommand, Result>
{
    public async ValueTask<Result> Handle(SetClassGroupActiveCommand command, CancellationToken ct)
    {
        var group = await groups.GetAsync(command.Id, ct);
        if (group is null || group.SchoolId != scope.SchoolId || !await visibility.CanSeeAsync(group.Id, ct))
            return Result.Failure(ClassGroupErrors.NotFound);
        var changed = group.SetActive(command.Active, clock.GetUtcNow());
        if (changed.IsFailure) return changed;
        await groups.UpdateAsync(group, ct);
        return Result.Success();
    }
}

internal sealed class RenameHoldingClassHandler(IClassGroupRepository groups, ISchoolScope scope, TimeProvider clock)
    : ICommandHandler<RenameHoldingClassCommand, Result>
{
    public async ValueTask<Result> Handle(RenameHoldingClassCommand command, CancellationToken ct)
    {
        var group = await groups.GetAsync(command.Id, ct);
        if (group is null || group.SchoolId != scope.SchoolId || !group.IsHolding)
            return Result.Failure(ClassGroupErrors.NotFound);
        if (scope.Role is not (Role.Manager or Role.TenantAdmin or Role.PlatformAdmin))
            return Result.Failure(AccessErrors.PermissionDenied);
        var renamed = group.RenameHolding(command.Name, clock.GetUtcNow());
        if (renamed.IsFailure) return renamed;
        await groups.UpdateAsync(group, ct);
        return Result.Success();
    }
}
