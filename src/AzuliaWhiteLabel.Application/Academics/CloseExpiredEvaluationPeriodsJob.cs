using AzuliaWhiteLabel.Application.Common.Interfaces;

namespace AzuliaWhiteLabel.Application.Academics;

/// <summary>Closes the evaluation periods whose last day has passed (task 031), every day after midnight.</summary>
internal sealed class CloseExpiredEvaluationPeriodsJob(IEvaluationPeriodMaintenance periods, TimeProvider clock) : IScheduledJob
{
    // Periods end at the end of their last day, in the time zone of Brazil (BRT, no daylight saving).
    private static readonly TimeSpan Brazil = TimeSpan.FromHours(-3);

    public string Name => "close-expired-evaluation-periods";

    public string Cron => "5 0 * * *";

    public async Task<string> RunAsync(CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var today = DateOnly.FromDateTime(now.ToOffset(Brazil).DateTime);
        var closed = await periods.CloseExpiredAsync(today, now, ct);
        return $"{closed} period(s) closed";
    }
}
