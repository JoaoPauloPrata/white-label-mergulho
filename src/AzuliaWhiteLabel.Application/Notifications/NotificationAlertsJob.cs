using AzuliaWhiteLabel.Application.Common.Interfaces;

namespace AzuliaWhiteLabel.Application.Notifications;

/// <summary>Automatic alerts of every school (task 111), written in bulk by the database.</summary>
public interface IAlertGenerator
{
    /// <summary>Returns the number of notifications created per alert type.</summary>
    Task<IReadOnlyDictionary<string, int>> GenerateAsync(DateOnly today, DateTimeOffset now, CancellationToken ct);
}

/// <summary>
/// Daily alerts: consecutive absences, low attendance, students awaiting allocation, evaluation periods starting and
/// ending, students without evaluation near the end of the period. Each alert has a dedup key, so running the job
/// twice in a day creates nothing new; school preferences (task 030) are honored.
/// </summary>
internal sealed class NotificationAlertsJob(IAlertGenerator alerts, TimeProvider clock) : IScheduledJob
{
    private static readonly TimeSpan Brazil = TimeSpan.FromHours(-3);

    public string Name => "notification-alerts";

    public string Cron => "0 7 * * *";

    public async Task<string> RunAsync(CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var created = await alerts.GenerateAsync(DateOnly.FromDateTime(now.ToOffset(Brazil).DateTime), now, ct);
        return string.Join(", ", created.Select(p => $"{p.Key}={p.Value}"));
    }
}
