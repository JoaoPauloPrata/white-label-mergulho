using AzuliaWhiteLabel.Application.Academics;
using AzuliaWhiteLabel.Application.Common.Interfaces;
using AzuliaWhiteLabel.Application.Notifications;
using AzuliaWhiteLabel.Domain.Notifications;
using AzuliaWhiteLabel.Application.Students;
using AzuliaWhiteLabel.Domain.Academics;
using AzuliaWhiteLabel.Domain.Access;
using AzuliaWhiteLabel.Domain.Common;
using AzuliaWhiteLabel.Domain.Evaluations;
using AzuliaWhiteLabel.Domain.Students;
using Mediator;

namespace AzuliaWhiteLabel.Application.Evaluations;

public sealed record GetEvaluationModelQuery : IQuery<Result<EvaluationModel>>;
public sealed record SaveEvaluationModelCommand(EvaluationModel Model) : ICommand<Result>;

/// <summary>Students and evaluations of the active period (task 072). Null period: the active one.</summary>
public sealed record ListEvaluationsQuery(Guid? PeriodId, EvaluationFilter Filter) : IQuery<Result<IReadOnlyList<EvaluationListItemDto>>>;

public sealed record GetEvaluationQuery(Guid Id) : IQuery<Result<EvaluationDto>>;
public sealed record ListStudentEvaluationsQuery(Guid StudentId) : IQuery<Result<IReadOnlyList<EvaluationSummaryDto>>>;

/// <summary>Opens the evaluation of a student in the active period (one per student per period).</summary>
public sealed record StartEvaluationCommand(Guid StudentId) : ICommand<Result<Guid>>;

/// <param name="CompetencyGrades">Competency id → grade key (null: not graded).</param>
/// <param name="AttitudeOptions">Option key per attitude, in the model order.</param>
public sealed record SaveEvaluationCommand(
    Guid Id, IReadOnlyDictionary<Guid, string?> CompetencyGrades, IReadOnlyList<string?> AttitudeOptions, string? Notes)
    : ICommand<Result>;

public sealed record SubmitEvaluationCommand(Guid Id) : ICommand<Result>;
public sealed record ApproveEvaluationCommand(Guid Id, string? Notes) : ICommand<Result>;
public sealed record RejectEvaluationCommand(Guid Id, string Reason) : ICommand<Result>;

/// <summary>Management confirms (promote) or declines the promotion left pending by a self-approval.</summary>
public sealed record DecidePromotionCommand(Guid Id, bool Promote) : ICommand<Result>;

internal sealed class GetEvaluationModelHandler(IEvaluationModelRepository models) : IQueryHandler<GetEvaluationModelQuery, Result<EvaluationModel>>
{
    public async ValueTask<Result<EvaluationModel>> Handle(GetEvaluationModelQuery query, CancellationToken ct)
        => Result.Success(await models.GetAsync(ct));
}

internal sealed class SaveEvaluationModelHandler(IEvaluationModelRepository models) : ICommandHandler<SaveEvaluationModelCommand, Result>
{
    public async ValueTask<Result> Handle(SaveEvaluationModelCommand command, CancellationToken ct)
    {
        var valid = command.Model.Validate();
        if (valid.IsFailure) return valid;
        await models.SaveAsync(command.Model, ct);
        return Result.Success();
    }
}

/// <summary>Rules shared by the evaluation commands: who sees, edits and approves.</summary>
internal sealed class EvaluationAccess(
    IEvaluationRepository evaluations, IStudentQueries students, ISchoolSettingsRepository settings, ISchoolScope scope,
    ICurrentUser user)
{
    public async Task<Result<Evaluation>> LoadVisibleAsync(Guid id, CancellationToken ct)
    {
        var evaluation = await evaluations.GetAsync(id, ct);
        if (evaluation is null || evaluation.SchoolId != scope.SchoolId || !await students.CanSeeAsync(evaluation.StudentId, ct))
            return Result.Failure<Evaluation>(EvaluationErrors.NotFound);
        return Result.Success(evaluation);
    }

    /// <summary>Editing and sending belong to the evaluator (R4: write scoped by authorship).</summary>
    public Result EnsureAuthor(Evaluation evaluation)
        => evaluation.EvaluatorId == user.UserId ? Result.Success() : Result.Failure(EvaluationErrors.NotAuthor);

    /// <summary>Coordinators, managers and admins approve; the evaluator teacher only when the school allows it.</summary>
    public async Task<Result> EnsureApproverAsync(Evaluation evaluation, CancellationToken ct)
    {
        if (scope.Has(Permission.ApproveEvaluations)) return Result.Success();
        if (evaluation.EvaluatorId == user.UserId && (await settings.GetAsync(scope.SchoolId, ct)).TeacherCanApproveEvaluations)
            return Result.Success();
        return Result.Failure(EvaluationErrors.CannotApprove);
    }

    /// <summary>Moving students and their levels is a management action (task 073).</summary>
    public bool Manages => scope.Has(Permission.ManageStudents);
}

/// <summary>Promotes the student to the next active level of the tenant ladder and records the history.</summary>
internal sealed class LevelPromotion(
    IStudentRepository students, ILevelRepository levels, ILevelHistoryRepository history, ICurrentUser user, TimeProvider clock)
{
    public async Task PromoteAsync(Guid studentId, Guid? evaluationId, CancellationToken ct)
    {
        var student = await students.GetAsync(studentId, ct);
        if (student is null || student.LevelId is null) return;

        var ladder = (await levels.ListAsync(ct)).Where(l => l.IsActive).OrderBy(l => l.Order).ToList();
        var index = ladder.FindIndex(l => l.Id == student.LevelId);
        if (index < 0 || index == ladder.Count - 1) return; // unknown or already at the top level

        var now = clock.GetUtcNow();
        var from = student.LevelId;
        student.SetLevel(ladder[index + 1].Id, now);
        await students.UpdateAsync(student, ct);
        await history.AddAsync(student.Id, from, student.LevelId, evaluationId, user.UserId, now, ct);
    }
}

internal sealed class ListEvaluationsHandler(IEvaluationPeriodRepository periods, IEvaluationQueries queries, ISchoolScope scope)
    : IQueryHandler<ListEvaluationsQuery, Result<IReadOnlyList<EvaluationListItemDto>>>
{
    public async ValueTask<Result<IReadOnlyList<EvaluationListItemDto>>> Handle(ListEvaluationsQuery query, CancellationToken ct)
    {
        var period = query.PeriodId is { } id ? await periods.GetAsync(id, ct) : await periods.GetActiveAsync(scope.SchoolId, ct);
        if (period is null || period.SchoolId != scope.SchoolId)
            return Result.Failure<IReadOnlyList<EvaluationListItemDto>>(EvaluationPeriodErrors.NoActivePeriod);
        return Result.Success(await queries.ListAsync(period.Id, query.Filter, ct));
    }
}

internal sealed class GetEvaluationHandler(EvaluationAccess access, IEvaluationQueries queries)
    : IQueryHandler<GetEvaluationQuery, Result<EvaluationDto>>
{
    public async ValueTask<Result<EvaluationDto>> Handle(GetEvaluationQuery query, CancellationToken ct)
    {
        var visible = await access.LoadVisibleAsync(query.Id, ct);
        if (visible.IsFailure) return Result.Failure<EvaluationDto>(visible.Error);
        return await queries.GetAsync(query.Id, ct) is { } dto ? Result.Success(dto) : Result.Failure<EvaluationDto>(EvaluationErrors.NotFound);
    }
}

internal sealed class ListStudentEvaluationsHandler(IStudentQueries students, IEvaluationQueries queries)
    : IQueryHandler<ListStudentEvaluationsQuery, Result<IReadOnlyList<EvaluationSummaryDto>>>
{
    public async ValueTask<Result<IReadOnlyList<EvaluationSummaryDto>>> Handle(ListStudentEvaluationsQuery query, CancellationToken ct)
        => await students.CanSeeAsync(query.StudentId, ct)
            ? Result.Success(await queries.ForStudentAsync(query.StudentId, ct))
            : Result.Failure<IReadOnlyList<EvaluationSummaryDto>>(StudentErrors.NotFound);
}

internal sealed class StartEvaluationHandler(
    IEvaluationRepository evaluations, IEvaluationPeriodRepository periods, IEvaluationModelRepository models,
    IEvaluationQueries queries, IStudentRepository students, IStudentQueries studentQueries, IEnrollmentRepository enrollments,
    ILevelRepository levels, ISchoolScope scope, ITenantContext tenant, ICurrentUser user, TimeProvider clock)
    : ICommandHandler<StartEvaluationCommand, Result<Guid>>
{
    public async ValueTask<Result<Guid>> Handle(StartEvaluationCommand command, CancellationToken ct)
    {
        var period = await periods.GetActiveAsync(scope.SchoolId, ct);
        if (period is null) return Result.Failure<Guid>(EvaluationPeriodErrors.NoActivePeriod);

        var student = await students.GetAsync(command.StudentId, ct);
        if (student is null || student.SchoolId != scope.SchoolId || !student.IsActive
            || !await studentQueries.CanSeeAsync(student.Id, ct))
            return Result.Failure<Guid>(StudentErrors.NotFound);

        if (await evaluations.FindAsync(period.Id, student.Id, ct) is not null)
            return Result.Failure<Guid>(EvaluationErrors.AlreadyExists);

        var level = student.LevelId is { } levelId ? await levels.GetAsync(levelId, ct) : null;
        var (lessons, attended) = await queries.AttendanceAsync(student.Id, period.StartDate, period.EndDate, ct);
        var classGroupId = (await enrollments.GetActiveAsync(student.Id, ct)).FirstOrDefault()?.ClassGroupId;

        var evaluation = Evaluation.Start(tenant.TenantId, scope.SchoolId, period.Id, student.Id, student.LevelId, classGroupId,
            user.UserId, await models.GetAsync(ct), level?.Competencies.Select(c => (c.Id, c.Name)).ToList() ?? [],
            lessons, attended, clock.GetUtcNow());

        var added = await evaluations.AddAsync(evaluation, ct);
        return added.IsSuccess ? Result.Success(evaluation.Id) : Result.Failure<Guid>(added.Error);
    }
}

internal sealed class SaveEvaluationHandler(
    EvaluationAccess access, IEvaluationRepository evaluations, IEvaluationPeriodRepository periods, IEvaluationQueries queries,
    TimeProvider clock) : ICommandHandler<SaveEvaluationCommand, Result>
{
    public async ValueTask<Result> Handle(SaveEvaluationCommand command, CancellationToken ct)
    {
        var loaded = await access.LoadVisibleAsync(command.Id, ct);
        if (loaded.IsFailure) return loaded;
        var evaluation = loaded.Value;
        var author = access.EnsureAuthor(evaluation);
        if (author.IsFailure) return author;

        // Attendance is read again on every save: lessons recorded after the start count.
        var period = await periods.GetAsync(evaluation.PeriodId, ct);
        var (lessons, attended) = await queries.AttendanceAsync(evaluation.StudentId, period!.StartDate, period.EndDate, ct);

        var graded = evaluation.Grade(command.CompetencyGrades, command.AttitudeOptions, command.Notes, lessons, attended,
            clock.GetUtcNow());
        if (graded.IsFailure) return graded;
        await evaluations.UpdateAsync(evaluation, ct);
        return Result.Success();
    }
}

internal sealed class SubmitEvaluationHandler(
    EvaluationAccess access, IEvaluationRepository evaluations, INotifier notifier, INotificationRecipients recipients,
    TimeProvider clock)
    : ICommandHandler<SubmitEvaluationCommand, Result>
{
    public async ValueTask<Result> Handle(SubmitEvaluationCommand command, CancellationToken ct)
    {
        var loaded = await access.LoadVisibleAsync(command.Id, ct);
        if (loaded.IsFailure) return loaded;
        var author = access.EnsureAuthor(loaded.Value);
        if (author.IsFailure) return author;

        var submitted = loaded.Value.Submit(clock.GetUtcNow());
        if (submitted.IsFailure) return submitted;
        await evaluations.UpdateAsync(loaded.Value, ct);
        await notifier.NotifyAsync(loaded.Value.SchoolId, await recipients.ManagementAsync(loaded.Value.SchoolId, ct),
            NotificationType.EvaluationSubmitted, Data(loaded.Value), ct: ct);
        return Result.Success();
    }

    internal static Dictionary<string, string> Data(Evaluation e) => new()
    {
        ["evaluationId"] = e.Id.ToString(), ["studentId"] = e.StudentId.ToString()
    };
}

internal sealed class ApproveEvaluationHandler(
    EvaluationAccess access, IEvaluationRepository evaluations, LevelPromotion promotion, INotifier notifier,
    INotificationRecipients recipients, ICurrentUser user, TimeProvider clock)
    : ICommandHandler<ApproveEvaluationCommand, Result>
{
    public async ValueTask<Result> Handle(ApproveEvaluationCommand command, CancellationToken ct)
    {
        var loaded = await access.LoadVisibleAsync(command.Id, ct);
        if (loaded.IsFailure) return loaded;
        var allowed = await access.EnsureApproverAsync(loaded.Value, ct);
        if (allowed.IsFailure) return allowed;

        var promoteNow = loaded.Value.Approve(user.UserId, access.Manages, command.Notes, clock.GetUtcNow());
        if (promoteNow.IsFailure) return promoteNow;
        await evaluations.UpdateAsync(loaded.Value, ct);
        if (promoteNow.Value) await promotion.PromoteAsync(loaded.Value.StudentId, loaded.Value.Id, ct);

        var data = SubmitEvaluationHandler.Data(loaded.Value);
        await notifier.NotifyAsync(loaded.Value.SchoolId, [loaded.Value.EvaluatorId], NotificationType.EvaluationApproved, data, ct: ct);
        if (promoteNow.Value)
            await notifier.NotifyAsync(loaded.Value.SchoolId, [loaded.Value.EvaluatorId], NotificationType.LevelPromoted, data, ct: ct);
        if (loaded.Value.PendingPromotion)
            await notifier.NotifyAsync(loaded.Value.SchoolId, await recipients.ManagementAsync(loaded.Value.SchoolId, ct),
                NotificationType.LevelPromotionPending, data, ct: ct);
        return Result.Success();
    }
}

internal sealed class RejectEvaluationHandler(
    EvaluationAccess access, IEvaluationRepository evaluations, INotifier notifier, ICurrentUser user, TimeProvider clock)
    : ICommandHandler<RejectEvaluationCommand, Result>
{
    public async ValueTask<Result> Handle(RejectEvaluationCommand command, CancellationToken ct)
    {
        var loaded = await access.LoadVisibleAsync(command.Id, ct);
        if (loaded.IsFailure) return loaded;
        var allowed = await access.EnsureApproverAsync(loaded.Value, ct);
        if (allowed.IsFailure) return allowed;

        var rejected = loaded.Value.Reject(user.UserId, command.Reason, clock.GetUtcNow());
        if (rejected.IsFailure) return rejected;
        await evaluations.UpdateAsync(loaded.Value, ct);
        await notifier.NotifyAsync(loaded.Value.SchoolId, [loaded.Value.EvaluatorId], NotificationType.EvaluationRejected,
            SubmitEvaluationHandler.Data(loaded.Value), ct: ct);
        return Result.Success();
    }
}

internal sealed class DecidePromotionHandler(
    EvaluationAccess access, IEvaluationRepository evaluations, LevelPromotion promotion, TimeProvider clock)
    : ICommandHandler<DecidePromotionCommand, Result>
{
    public async ValueTask<Result> Handle(DecidePromotionCommand command, CancellationToken ct)
    {
        if (!access.Manages) return Result.Failure(AccessErrors.PermissionDenied);
        var loaded = await access.LoadVisibleAsync(command.Id, ct);
        if (loaded.IsFailure) return loaded;

        var decided = loaded.Value.DecidePromotion(clock.GetUtcNow());
        if (decided.IsFailure) return decided;
        await evaluations.UpdateAsync(loaded.Value, ct);
        if (command.Promote) await promotion.PromoteAsync(loaded.Value.StudentId, loaded.Value.Id, ct);
        return Result.Success();
    }
}
