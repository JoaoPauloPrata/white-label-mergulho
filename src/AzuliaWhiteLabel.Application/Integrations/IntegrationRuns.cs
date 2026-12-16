using System.Collections.Concurrent;
using AzuliaWhiteLabel.Application.Platform;
using AzuliaWhiteLabel.Domain.Common;
using AzuliaWhiteLabel.Domain.Integrations;
using Microsoft.Extensions.DependencyInjection;

namespace AzuliaWhiteLabel.Application.Integrations;

/// <summary>
/// Background runs of the integrations (task 124): a Tecnofit listing reads one contract list per person, so a school
/// of 500 students takes minutes, far beyond an HTTP request. The screen starts the run, gets the id and follows it.
/// <para>
/// One run per school at a time, on this API instance (production runs one machine; see <c>fly.toml</c>). The state
/// lives in memory: a restart loses the runs going on, and their outcome is a "run not found" on the screen; the vendor
/// was only being read, so nothing is half-applied (the write phase is one transaction).
/// </para>
/// </summary>
internal sealed class IntegrationRuns(IServiceScopeFactory scopes, TimeProvider clock) : IIntegrationRuns, IDisposable
{
    private static readonly TimeSpan KeepFinished = TimeSpan.FromHours(6);

    private readonly ConcurrentDictionary<Guid, byte> _busySchools = new();
    private readonly ConcurrentDictionary<Guid, Run> _runs = new();
    private readonly CancellationTokenSource _stopping = new();

    public Result<Guid> Start(Guid tenantId, Guid schoolId, string trigger)
    {
        Forget();
        if (!_busySchools.TryAdd(schoolId, 0)) return Result.Failure<Guid>(IntegrationErrors.RunInProgress);

        var run = new Run(Guid.CreateVersion7(), tenantId, schoolId, trigger);
        _runs[run.Id] = run;
        _ = Task.Run(async () =>
        {
            try
            {
                await ExecuteAsync(run, _stopping.Token);
            }
            finally
            {
                _busySchools.TryRemove(schoolId, out _);
            }
        }, CancellationToken.None);
        return Result.Success(run.Id);
    }

    public IntegrationRunStateDto? Find(Guid tenantId, Guid schoolId, Guid runId)
        => _runs.TryGetValue(runId, out var run) && run.TenantId == tenantId && run.SchoolId == schoolId ? run.State() : null;

    public async Task<string> RunAsync(Guid tenantId, Guid schoolId, string trigger, CancellationToken ct)
    {
        if (!_busySchools.TryAdd(schoolId, 0)) return "busy";
        try
        {
            var run = new Run(Guid.CreateVersion7(), tenantId, schoolId, trigger);
            await ExecuteAsync(run, ct);
            return run.Status;
        }
        finally
        {
            _busySchools.TryRemove(schoolId, out _);
        }
    }

    private async Task ExecuteAsync(Run run, CancellationToken ct)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<ITenantContextSetter>().Use(run.TenantId);
            var result = await scope.ServiceProvider.GetRequiredService<ReconciliationService>()
                .RunAsync(run.Id, run.SchoolId, run.Trigger, run, ct);
            if (result.IsSuccess) run.Finish(result.Value.Status, result.Value, result.Value.ErrorCode, clock.GetUtcNow());
            else run.Finish("error", null, result.Error.Code, clock.GetUtcNow());
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            // Unexpected (database down, bug): the transaction was rolled back; the screen shows a generic error.
            run.Finish("error", null, null, clock.GetUtcNow());
        }
        catch (OperationCanceledException)
        {
            run.Finish("error", null, null, clock.GetUtcNow());
        }
    }

    private void Forget()
    {
        var limit = clock.GetUtcNow() - KeepFinished;
        foreach (var (id, run) in _runs)
            if (run.FinishedAt < limit) _runs.TryRemove(id, out _);
    }

    public void Dispose()
    {
        _stopping.Cancel();
        _stopping.Dispose();
    }

    /// <summary>State of one run; written by its background task, read by the screen.</summary>
    private sealed class Run(Guid id, Guid tenantId, Guid schoolId, string trigger) : IProgress<VendorProgress>
    {
        private volatile IntegrationRunStateDto? _final;
        private VendorProgress? _progress;

        public Guid Id { get; } = id;
        public Guid TenantId { get; } = tenantId;
        public Guid SchoolId { get; } = schoolId;
        public string Trigger { get; } = trigger;
        public string Status => _final?.Status ?? "running";
        public DateTimeOffset? FinishedAt { get; private set; }

        public void Report(VendorProgress value) => Volatile.Write(ref _progress, value);

        public void Finish(string status, ReconciliationResultDto? result, string? errorCode, DateTimeOffset now)
        {
            FinishedAt = now;
            _final = new IntegrationRunStateDto(Id, Trigger, status, Volatile.Read(ref _progress), result, errorCode);
        }

        public IntegrationRunStateDto State()
            => _final ?? new IntegrationRunStateDto(Id, Trigger, "running", Volatile.Read(ref _progress), null, null);
    }
}
