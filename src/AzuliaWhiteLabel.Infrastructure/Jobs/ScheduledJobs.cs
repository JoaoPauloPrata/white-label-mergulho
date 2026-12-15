using AzuliaWhiteLabel.Application.Common.Interfaces;
using AzuliaWhiteLabel.Infrastructure.Persistence;
using Cronos;
using Dapper;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AzuliaWhiteLabel.Infrastructure.Jobs;

/// <summary>
/// Scheduler of the platform routines (task 033). Registered only with <c>Jobs:Enabled=true</c>: a local API never
/// fires jobs by accident. Each minute it runs the jobs that became due; with several API instances, a Postgres
/// advisory lock per job lets only one of them run it, and every execution is logged in <c>job_runs</c>.
/// </summary>
internal sealed class JobScheduler(IServiceScopeFactory scopes, TimeProvider clock, ILogger<JobScheduler> logger)
    : BackgroundService
{
    private static readonly TimeZoneInfo Brazil = TimeZoneInfo.CreateCustomTimeZone("BRT", TimeSpan.FromHours(-3), "BRT", "BRT");

    private readonly Dictionary<string, DateTimeOffset> _lastCheck = [];

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1), clock);
        do
        {
            await RunDueAsync(stoppingToken);
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task RunDueAsync(CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        await using var probe = scopes.CreateAsyncScope();
        var names = probe.ServiceProvider.GetServices<IScheduledJob>().Select(j => (j.Name, j.Cron)).ToList();

        foreach (var (name, cron) in names)
        {
            var since = _lastCheck.GetValueOrDefault(name, now.AddMinutes(-1));
            _lastCheck[name] = now;
            var next = CronExpression.Parse(cron).GetNextOccurrence(since.UtcDateTime, Brazil);
            if (next is null || next > now.UtcDateTime) continue;

            try
            {
                await JobRunner.RunAsync(scopes, name, clock, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Job {Job} failed.", name);
            }
        }
    }
}

/// <summary>Runs one job by name with the lock and the run log. Also used by tests and manual triggers.</summary>
internal static class JobRunner
{
    public static async Task<string> RunAsync(IServiceScopeFactory scopes, string name, TimeProvider clock, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var job = scope.ServiceProvider.GetServices<IScheduledJob>().Single(j => j.Name == name);
        var session = scope.ServiceProvider.GetRequiredService<DbSession>();
        var runId = Guid.CreateVersion7();

        await session.BeginAsync(ct);
        var connection = await session.GetConnectionAsync(ct);

        // Held until the transaction ends: another instance running the same job skips it.
        var locked = await connection.ExecuteScalarAsync<bool>(new CommandDefinition(
            "select pg_try_advisory_xact_lock(hashtext(@Name));", new { Name = name }, session.Transaction, cancellationToken: ct));
        if (!locked)
        {
            await session.RollbackAsync(ct);
            await LogAsync(scopes, runId, name, clock.GetUtcNow(), "skipped", "Running in another instance.", ct);
            return "skipped";
        }

        var started = clock.GetUtcNow();
        try
        {
            var summary = await job.RunAsync(ct);
            await session.CommitAsync(ct);
            await LogAsync(scopes, runId, name, started, "succeeded", summary, ct);
            return summary;
        }
        catch (Exception ex)
        {
            await session.RollbackAsync(CancellationToken.None);
            await LogAsync(scopes, runId, name, started, "failed", ex.Message, CancellationToken.None);
            throw;
        }
    }

    private static async Task LogAsync(IServiceScopeFactory scopes, Guid id, string job, DateTimeOffset started, string status,
        string details, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var session = scope.ServiceProvider.GetRequiredService<DbSession>();
        var connection = await session.GetConnectionAsync(ct);
        await connection.ExecuteAsync(new CommandDefinition("""
            insert into job_runs (id, job, started_at, finished_at, status, details)
            values (@Id, @Job, @StartedAt, now(), @Status, left(@Details, 4000));
            """, new { Id = id, Job = job, StartedAt = started, Status = status, Details = details }, cancellationToken: ct));
    }
}

/// <summary>Public entry point to run a job now (tests, operations).</summary>
public interface IJobTrigger
{
    Task<string> RunNowAsync(string name, CancellationToken ct);
}

internal sealed class JobTrigger(IServiceScopeFactory scopes, TimeProvider clock) : IJobTrigger
{
    public Task<string> RunNowAsync(string name, CancellationToken ct) => JobRunner.RunAsync(scopes, name, clock, ct);
}
