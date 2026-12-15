using AzuliaWhiteLabel.Application.Common.Interfaces;
using AzuliaWhiteLabel.Domain.Academics;
using AzuliaWhiteLabel.Domain.Common;
using Mediator;

namespace AzuliaWhiteLabel.Application.Academics;

// ---- Audiences (tenant admins) ----

public sealed record ListAudiencesQuery : IQuery<Result<IReadOnlyList<AudienceDto>>>;
public sealed record CreateAudienceCommand(string Name) : ICommand<Result<Guid>>;
public sealed record RenameAudienceCommand(Guid Id, string Name) : ICommand<Result>;
public sealed record DeleteAudienceCommand(Guid Id) : ICommand<Result>;

internal sealed class ListAudiencesHandler(IAcademicQueries queries)
    : IQueryHandler<ListAudiencesQuery, Result<IReadOnlyList<AudienceDto>>>
{
    public async ValueTask<Result<IReadOnlyList<AudienceDto>>> Handle(ListAudiencesQuery query, CancellationToken ct)
        => Result.Success(await queries.ListAudiencesAsync(ct));
}

internal sealed class CreateAudienceHandler(IAudienceRepository audiences, ITenantContext tenant, TimeProvider clock)
    : ICommandHandler<CreateAudienceCommand, Result<Guid>>
{
    public async ValueTask<Result<Guid>> Handle(CreateAudienceCommand command, CancellationToken ct)
    {
        if (await audiences.NameExistsAsync(command.Name ?? string.Empty, null, ct))
            return Result.Failure<Guid>(AcademicErrors.AudienceNameUsed);
        var created = Audience.Create(tenant.TenantId, command.Name!, await audiences.NextOrderAsync(ct), clock.GetUtcNow());
        if (created.IsFailure) return Result.Failure<Guid>(created.Error);
        await audiences.AddAsync(created.Value, ct);
        return Result.Success(created.Value.Id);
    }
}

internal sealed class RenameAudienceHandler(IAudienceRepository audiences, TimeProvider clock)
    : ICommandHandler<RenameAudienceCommand, Result>
{
    public async ValueTask<Result> Handle(RenameAudienceCommand command, CancellationToken ct)
    {
        var audience = await audiences.GetAsync(command.Id, ct);
        if (audience is null) return Result.Failure(AcademicErrors.AudienceNotFound);
        if (await audiences.NameExistsAsync(command.Name ?? string.Empty, audience.Id, ct))
            return Result.Failure(AcademicErrors.AudienceNameUsed);
        var renamed = audience.Rename(command.Name!, clock.GetUtcNow());
        if (renamed.IsFailure) return renamed;
        await audiences.UpdateAsync(audience, ct);
        return Result.Success();
    }
}

internal sealed class DeleteAudienceHandler(IAudienceRepository audiences) : ICommandHandler<DeleteAudienceCommand, Result>
{
    public async ValueTask<Result> Handle(DeleteAudienceCommand command, CancellationToken ct)
    {
        if (await audiences.GetAsync(command.Id, ct) is null) return Result.Failure(AcademicErrors.AudienceNotFound);
        if (await audiences.IsInUseAsync(command.Id, ct)) return Result.Failure(AcademicErrors.AudienceInUse);
        await audiences.DeleteAsync(command.Id, ct);
        return Result.Success();
    }
}

// ---- Levels and competencies (tenant admins; read by every role) ----

public sealed record ListLevelsQuery(bool IncludeInactive) : IQuery<Result<IReadOnlyList<LevelDto>>>;

public sealed record CompetencyInput(Guid? Id, string Name, string? Category);

public sealed record SaveLevelCommand(
    Guid? Id, string Name, Guid? AudienceId, bool IsActive, IReadOnlyList<CompetencyInput> Competencies)
    : ICommand<Result<Guid>>;

/// <summary>New order of every level (ids from first to last).</summary>
public sealed record ReorderLevelsCommand(IReadOnlyList<Guid> LevelIds) : ICommand<Result>;

internal sealed class ListLevelsHandler(IAcademicQueries queries)
    : IQueryHandler<ListLevelsQuery, Result<IReadOnlyList<LevelDto>>>
{
    public async ValueTask<Result<IReadOnlyList<LevelDto>>> Handle(ListLevelsQuery query, CancellationToken ct)
        => Result.Success(await queries.ListLevelsAsync(query.IncludeInactive, ct));
}

internal sealed class SaveLevelHandler(
    ILevelRepository levels, IAudienceRepository audiences, ITenantContext tenant, TimeProvider clock)
    : ICommandHandler<SaveLevelCommand, Result<Guid>>
{
    public async ValueTask<Result<Guid>> Handle(SaveLevelCommand command, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        if (command.AudienceId is { } audienceId && await audiences.GetAsync(audienceId, ct) is null)
            return Result.Failure<Guid>(AcademicErrors.AudienceNotFound);
        if (await levels.NameExistsAsync(command.Name ?? string.Empty, command.Id, ct))
            return Result.Failure<Guid>(AcademicErrors.LevelNameUsed);

        Level level;
        var isNew = command.Id is null;
        if (isNew)
        {
            var created = Level.Create(tenant.TenantId, command.Name!, command.AudienceId,
                (await levels.ListAsync(ct)).Select(l => l.Order).DefaultIfEmpty(0).Max() + 1, now);
            if (created.IsFailure) return Result.Failure<Guid>(created.Error);
            level = created.Value;
            if (!command.IsActive) level.Update(level.Name, level.AudienceId, false, now);
        }
        else
        {
            var found = await levels.GetAsync(command.Id!.Value, ct);
            if (found is null) return Result.Failure<Guid>(AcademicErrors.LevelNotFound);
            var updated = found.Update(command.Name!, command.AudienceId, command.IsActive, now);
            if (updated.IsFailure) return Result.Failure<Guid>(updated.Error);
            level = found;
        }

        var competencies = level.SetCompetencies(
            command.Competencies.Select(c => (c.Id, c.Name, c.Category)).ToList(), now);
        if (competencies.IsFailure) return Result.Failure<Guid>(competencies.Error);

        if (isNew) await levels.AddAsync(level, ct);
        else await levels.UpdateAsync(level, ct);
        return Result.Success(level.Id);
    }
}

internal sealed class ReorderLevelsHandler(ILevelRepository levels, TimeProvider clock)
    : ICommandHandler<ReorderLevelsCommand, Result>
{
    public async ValueTask<Result> Handle(ReorderLevelsCommand command, CancellationToken ct)
    {
        var all = await levels.ListAsync(ct);
        if (all.Count != command.LevelIds.Count || all.Any(l => !command.LevelIds.Contains(l.Id)))
            return Result.Failure(AcademicErrors.OrderInvalid);

        var now = clock.GetUtcNow();
        foreach (var level in all)
        {
            var order = command.LevelIds.ToList().IndexOf(level.Id) + 1;
            if (order == level.Order) continue;
            level.MoveTo(order, now);
            await levels.UpdateAsync(level, ct);
        }
        return Result.Success();
    }
}

// ---- Evaluation periods (school settings) ----

public sealed record ListEvaluationPeriodsQuery : IQuery<Result<IReadOnlyList<EvaluationPeriodDto>>>;

/// <summary>Opens a period; the active one is closed in the same transaction.</summary>
public sealed record OpenEvaluationPeriodCommand(string Name, DateOnly StartDate, DateOnly EndDate) : ICommand<Result<Guid>>;

public sealed record CloseEvaluationPeriodCommand(Guid Id) : ICommand<Result>;

internal sealed class ListEvaluationPeriodsHandler(IAcademicQueries queries, ISchoolScope scope)
    : IQueryHandler<ListEvaluationPeriodsQuery, Result<IReadOnlyList<EvaluationPeriodDto>>>
{
    public async ValueTask<Result<IReadOnlyList<EvaluationPeriodDto>>> Handle(ListEvaluationPeriodsQuery query, CancellationToken ct)
        => Result.Success(await queries.ListPeriodsAsync(scope.SchoolId, ct));
}

internal sealed class OpenEvaluationPeriodHandler(
    IEvaluationPeriodRepository periods, ISchoolScope scope, ITenantContext tenant, TimeProvider clock)
    : ICommandHandler<OpenEvaluationPeriodCommand, Result<Guid>>
{
    public async ValueTask<Result<Guid>> Handle(OpenEvaluationPeriodCommand command, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var opened = EvaluationPeriod.Open(tenant.TenantId, scope.SchoolId, command.Name, command.StartDate, command.EndDate, now);
        if (opened.IsFailure) return Result.Failure<Guid>(opened.Error);

        if (await periods.GetActiveAsync(scope.SchoolId, ct) is { } active)
        {
            active.Close(now);
            await periods.UpdateAsync(active, ct);
        }

        var added = await periods.AddAsync(opened.Value, ct);
        return added.IsSuccess ? Result.Success(opened.Value.Id) : Result.Failure<Guid>(added.Error);
    }
}

internal sealed class CloseEvaluationPeriodHandler(IEvaluationPeriodRepository periods, ISchoolScope scope, TimeProvider clock)
    : ICommandHandler<CloseEvaluationPeriodCommand, Result>
{
    public async ValueTask<Result> Handle(CloseEvaluationPeriodCommand command, CancellationToken ct)
    {
        var period = await periods.GetAsync(command.Id, ct);
        if (period is null || period.SchoolId != scope.SchoolId) return Result.Failure(EvaluationPeriodErrors.NotFound);
        var closed = period.Close(clock.GetUtcNow());
        if (closed.IsFailure) return closed;
        await periods.UpdateAsync(period, ct);
        return Result.Success();
    }
}

// ---- School settings (task 030) ----

public sealed record GetSchoolSettingsQuery : IQuery<Result<SchoolSettingsDto>>;

public sealed record UpdateSchoolSettingsCommand(
    bool TeacherCanApproveEvaluations, IReadOnlyDictionary<string, bool>? Notifications, int? RenewalWarningDays = null)
    : ICommand<Result>;

internal sealed class GetSchoolSettingsHandler(ISchoolSettingsRepository settings, ISchoolScope scope)
    : IQueryHandler<GetSchoolSettingsQuery, Result<SchoolSettingsDto>>
{
    public async ValueTask<Result<SchoolSettingsDto>> Handle(GetSchoolSettingsQuery query, CancellationToken ct)
    {
        var current = await settings.GetAsync(scope.SchoolId, ct);
        return Result.Success(new SchoolSettingsDto(current.TeacherCanApproveEvaluations,
            current.Notifications.ToDictionary(p => p.Key, p => p.Value), current.RenewalWarningDays));
    }
}

internal sealed class UpdateSchoolSettingsHandler(ISchoolSettingsRepository settings, ISchoolScope scope, TimeProvider clock)
    : ICommandHandler<UpdateSchoolSettingsCommand, Result>
{
    public async ValueTask<Result> Handle(UpdateSchoolSettingsCommand command, CancellationToken ct)
    {
        var current = await settings.GetAsync(scope.SchoolId, ct);
        var notifications = command.Notifications ?? new Dictionary<string, bool>();
        if (notifications.Keys.Any(k => k.Length is 0 or > 60)) return Result.Failure(GeneralErrors.ValidationFailed);
        var updated = current.Update(command.TeacherCanApproveEvaluations, notifications,
            command.RenewalWarningDays ?? current.RenewalWarningDays, clock.GetUtcNow());
        if (updated.IsFailure) return updated;
        await settings.SaveAsync(current, ct);
        return Result.Success();
    }
}
