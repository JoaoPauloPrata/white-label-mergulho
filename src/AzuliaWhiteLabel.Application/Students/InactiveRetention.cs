using AzuliaWhiteLabel.Application.Common.Interfaces;
using AzuliaWhiteLabel.Domain.Common;
using Mediator;

namespace AzuliaWhiteLabel.Application.Students;

/// <summary>Retention of inactive students (task 052): after N days inactive the student and its history are deleted.</summary>
public interface IStudentRetentionStore
{
    /// <summary>Days of the request tenant; null = never delete.</summary>
    Task<int?> GetRetentionDaysAsync(CancellationToken ct);

    Task SaveRetentionDaysAsync(int? days, DateTimeOffset now, CancellationToken ct);

    /// <summary>Platform job: deletes the students past the retention of their tenant, logging each one. Returns the count.</summary>
    Task<int> PurgeAsync(DateTimeOffset now, CancellationToken ct);
}

public sealed record StudentRetentionDto(int? Days);

public sealed record GetStudentRetentionQuery : IQuery<Result<StudentRetentionDto>>;

public sealed record SaveStudentRetentionCommand(int? Days) : ICommand<Result>;

internal sealed class GetStudentRetentionHandler(IStudentRetentionStore store) : IQueryHandler<GetStudentRetentionQuery, Result<StudentRetentionDto>>
{
    public async ValueTask<Result<StudentRetentionDto>> Handle(GetStudentRetentionQuery query, CancellationToken ct)
        => Result.Success(new StudentRetentionDto(await store.GetRetentionDaysAsync(ct)));
}

internal sealed class SaveStudentRetentionHandler(IStudentRetentionStore store, TimeProvider clock) : ICommandHandler<SaveStudentRetentionCommand, Result>
{
    public async ValueTask<Result> Handle(SaveStudentRetentionCommand command, CancellationToken ct)
    {
        if (command.Days is < 30 or > 3650) return Result.Failure(GeneralErrors.ValidationFailed);
        await store.SaveRetentionDaysAsync(command.Days, clock.GetUtcNow(), ct);
        return Result.Success();
    }
}

internal sealed class PurgeInactiveStudentsJob(IStudentRetentionStore store, TimeProvider clock) : IScheduledJob
{
    public string Name => "purge-inactive-students";

    public string Cron => "30 3 * * *";

    public async Task<string> RunAsync(CancellationToken ct) => $"{await store.PurgeAsync(clock.GetUtcNow(), ct)} student(s) deleted";
}
