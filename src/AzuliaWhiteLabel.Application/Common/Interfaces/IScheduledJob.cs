namespace AzuliaWhiteLabel.Application.Common.Interfaces;

/// <summary>
/// A platform routine run by the scheduler (task 033). It runs inside a transaction of its own and must be
/// idempotent: running twice in a row does no harm.
/// </summary>
public interface IScheduledJob
{
    /// <summary>Stable name, also the key of the cross-instance lock and of the run log.</summary>
    string Name { get; }

    /// <summary>Cron expression (5 fields), evaluated in the time zone of Brazil (BRT).</summary>
    string Cron { get; }

    /// <summary>Returns a short summary for the run log.</summary>
    Task<string> RunAsync(CancellationToken ct);
}
