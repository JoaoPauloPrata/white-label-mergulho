using AzuliaWhiteLabel.Application.Academics;
using AzuliaWhiteLabel.Application.Common.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AzuliaWhiteLabel.Infrastructure.Jobs;

/// <summary>
/// Routines of the platform (task 033), run by the API process every hour. Each one is idempotent, so more than
/// one API instance running them at the same time is harmless. Disabled with <c>Jobs:Enabled=false</c> (tests).
/// </summary>
internal sealed class ScheduledJobs(IServiceScopeFactory scopes, TimeProvider clock, ILogger<ScheduledJobs> logger)
    : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromHours(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval, clock);
        do
        {
            try
            {
                await RunOnceAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Scheduled jobs failed; retrying on the next tick.");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    public async Task RunOnceAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var periods = scope.ServiceProvider.GetRequiredService<IEvaluationPeriodMaintenance>();

        // Periods end at the end of their last day, in the time zone of Brazil (BRT, no daylight saving).
        var now = clock.GetUtcNow();
        var today = DateOnly.FromDateTime(now.ToOffset(TimeSpan.FromHours(-3)).DateTime);

        await unitOfWork.BeginAsync(ct);
        var closed = await periods.CloseExpiredAsync(today, now, ct);
        await unitOfWork.CommitAsync(ct);

        if (closed > 0) logger.LogInformation("Closed {Count} expired evaluation periods.", closed);
    }
}
