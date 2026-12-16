using System.Globalization;
using AzuliaWhiteLabel.Application.Common.Interfaces;
using AzuliaWhiteLabel.Application.Notifications;
using AzuliaWhiteLabel.Application.Platform;
using AzuliaWhiteLabel.Domain.Common;
using AzuliaWhiteLabel.Domain.Integrations;
using AzuliaWhiteLabel.Domain.Notifications;
using AzuliaWhiteLabel.Domain.Students;
using Microsoft.Extensions.DependencyInjection;

namespace AzuliaWhiteLabel.Application.Integrations;

public static class RunTriggers
{
    public const string Preview = "preview";
    public const string Manual = "manual";
    public const string Scheduled = "scheduled";
}

public static class RunStatuses
{
    public const string Previewed = "previewed";
    public const string Applied = "applied";
    public const string Failed = "failed";
    public const string Blocked = "blocked";
}

/// <summary>
/// One reconciliation run of a school (task 121): read the vendor completely or not at all (Lock A), plan, stop above
/// the deactivation limit (Lock B), write in bulk and log the run. Used by the screen (preview and apply) and by the
/// daily job. Vendor failures are runs too: they return success with status "failed" so the log survives the
/// transaction; only problems of configuration are errors.
/// </summary>
internal sealed class ReconciliationService(
    ISchoolIntegrationRepository integrations, IReconciliationStore store, IVendorConnectors connectors,
    ICredentialProtector protector, ITenantContext tenant, INotifier notifier, INotificationRecipients recipients,
    TimeProvider clock)
{
    public const string LimitPauseReason = "deactivationLimit";
    private const string GuardianUnknown = "Responsável não informado";
    private static readonly TimeSpan Brazil = TimeSpan.FromHours(-3);

    public async Task<Result<ReconciliationResultDto>> RunAsync(Guid schoolId, string trigger, CancellationToken ct)
    {
        var apply = trigger != RunTriggers.Preview;
        var integration = await integrations.GetAsync(schoolId, ct);
        if (integration is null) return Result.Failure<ReconciliationResultDto>(IntegrationErrors.NotConfigured);
        if (apply && integration.Status == IntegrationStatus.Paused) return Result.Failure<ReconciliationResultDto>(IntegrationErrors.Paused);

        var credential = await LoadCredentialAsync(integration, ct);
        if (credential.IsFailure) return Result.Failure<ReconciliationResultDto>(credential.Error);
        var connector = connectors.Find(integration.Vendor);
        if (connector is null) return Result.Failure<ReconciliationResultDto>(IntegrationErrors.ConnectorUnavailable);

        var started = clock.GetUtcNow();
        var listed = await connector.ListStudentsAsync(credential.Value, integration.Categories, ct);
        if (listed.IsFailure)
        {
            // Lock A: nothing is planned from a partial list.
            await LogAsync(integration, trigger, RunStatuses.Failed, null, listed.Error.Code, started, ct);
            return Result.Success(Empty(RunStatuses.Failed, integration.DeactivationLimitPct));
        }

        var today = DateOnly.FromDateTime(started.ToOffset(Brazil).DateTime);
        var plan = ReconciliationPlanner.Plan(listed.Value, await store.StudentsAsync(schoolId, ct),
            await store.LinksAsync(schoolId, integration.Vendor, ct), integration.MaxAge, today, fullScan: true);

        if (!apply)
        {
            await LogAsync(integration, trigger, RunStatuses.Previewed, plan, null, started, ct);
            return Result.Success(ToDto(RunStatuses.Previewed, plan, integration.DeactivationLimitPct));
        }

        if (plan.ExceedsDeactivationLimit(integration.DeactivationLimitPct) && !integration.OverrideLimitOnce)
        {
            // Lock B: nothing is applied and the scheduled runs stop until a person looks at it.
            integration.Pause(LimitPauseReason, clock.GetUtcNow());
            await integrations.SaveAsync(integration, ct);
            await LogAsync(integration, trigger, RunStatuses.Blocked, plan,
                ReconciliationPlanner.Describe(plan, integration.DeactivationLimitPct), started, ct);
            return Result.Success(ToDto(RunStatuses.Blocked, plan, integration.DeactivationLimitPct));
        }

        var now = clock.GetUtcNow();
        var created = await CreateStudentsAsync(schoolId, integration.Vendor, plan, now, ct);
        if (created.IsFailure) return Result.Failure<ReconciliationResultDto>(created.Error);
        if (plan.Links.Count > 0) await store.LinkAsync(schoolId, integration.Vendor, plan.Links, now, ct);
        if (plan.Deactivate.Count > 0)
            await store.DeactivateAsync(schoolId, plan.Deactivate.Select(d => d.StudentId).ToList(),
                await store.HoldingClassAsync(schoolId, "inactive", ct), now, ct);

        if (integration.OverrideLimitOnce)
        {
            integration.LimitOverrideUsed(now);
            await integrations.SaveAsync(integration, ct);
        }
        await LogAsync(integration, trigger, RunStatuses.Applied, plan, null, started, ct);

        if (plan.Create.Count > 0)
            await notifier.NotifyAsync(schoolId, await recipients.ManagementAsync(schoolId, ct), NotificationType.StudentsImported,
                new Dictionary<string, string> { ["count"] = plan.Create.Count.ToString(CultureInfo.InvariantCulture) }, ct: ct);

        return Result.Success(ToDto(RunStatuses.Applied, plan, integration.DeactivationLimitPct));
    }

    public async Task<Result<VendorCredential>> LoadCredentialAsync(SchoolIntegration integration, CancellationToken ct)
    {
        if (!integration.HasCredential || await integrations.GetCredentialAsync(integration.SchoolId, ct) is not { } data)
            return Result.Failure<VendorCredential>(IntegrationErrors.CredentialMissing);
        if (!protector.IsConfigured) return Result.Failure<VendorCredential>(IntegrationErrors.CredentialKeyMissing);
        return Result.Success(protector.Unprotect(data, tenant.TenantId, integration.SchoolId, integration.Vendor));
    }

    private async Task<Result> CreateStudentsAsync(Guid schoolId, IntegrationVendor vendor, ReconciliationPlan plan,
        DateTimeOffset now, CancellationToken ct)
    {
        if (plan.Create.Count == 0) return Result.Success();

        // New students wait for a class in "awaiting distribution": the vendor knows the contract, not the class.
        var waiting = await store.HoldingClassAsync(schoolId, "pending_distribution", ct);
        if (waiting is null) return Result.Failure(IntegrationErrors.NotConfigured);

        var students = new List<(Student, string)>();
        foreach (var item in plan.Create)
        {
            var person = item.Student;
            var data = new StudentData(person.Name.Trim(), person.BirthDate, ParseGender(person.Gender), null,
                new Guardian(string.IsNullOrWhiteSpace(person.GuardianName) ? GuardianUnknown : person.GuardianName.Trim(),
                    PhoneNumber.Create(person.Phone ?? "") is { IsSuccess: true } phone ? phone.Value : null,
                    EmailAddress.Create(person.Email ?? "") is { IsSuccess: true } email ? email.Value : null),
                false);
            var student = Student.Create(tenant.TenantId, schoolId, data, now);
            if (student.IsFailure) continue; // a name the school would not accept either; it shows up again next run
            student.Value.SetExternalId(person.ExternalPersonId, now);
            students.Add((student.Value, person.ExternalPersonId));
        }

        if (students.Count > 0) await store.CreateAsync(schoolId, vendor, students, waiting.Value, now, ct);
        return Result.Success();
    }

    private static Gender? ParseGender(string? gender) => gender switch
    {
        "female" => Gender.Female,
        "male" => Gender.Male,
        "other" => Gender.Other,
        _ => null
    };

    private Task LogAsync(SchoolIntegration integration, string trigger, string status, ReconciliationPlan? plan,
        string? message, DateTimeOffset started, CancellationToken ct)
        => store.AddRunAsync(new IntegrationRun(Guid.CreateVersion7(), integration.SchoolId, integration.Vendor, trigger, status,
            plan?.Listed ?? 0, plan?.Create.Count ?? 0, plan?.Deactivate.Count ?? 0, plan?.Links.Count ?? 0,
            plan?.Unchanged.Count ?? 0, plan?.Ignored.Count ?? 0, message, started, clock.GetUtcNow()), ct);

    private static ReconciliationResultDto Empty(string status, int limitPct) => new(status, 0, 0, limitPct, [], [], [], 0, 0);

    private static ReconciliationResultDto ToDto(string status, ReconciliationPlan plan, int limitPct) => new(
        status, plan.Listed, plan.ManagedActive, limitPct,
        plan.Create.Select(c => new PlanItemDto(c.Student.Name, null)).ToList(),
        plan.Deactivate.Select(d => new PlanItemDto(d.Name, d.Reason)).ToList(),
        plan.Ignored.Select(i => new PlanItemDto(i.Name, i.Reason)).ToList(),
        plan.Unchanged.Count, plan.Links.Count);
}

/// <summary>
/// Daily reconciliation of every school with it turned on (task 121), at 04:00 BRT. Each school runs in its own scope,
/// tenant and transaction: one school failing never stops or undoes the others.
/// </summary>
internal sealed class ReconciliationJob(IReconciliationSchedule schedule, IServiceScopeFactory scopes) : IScheduledJob
{
    public string Name => "integration-reconciliation";

    public string Cron => "0 4 * * *";

    public async Task<string> RunAsync(CancellationToken ct)
    {
        var counts = new Dictionary<string, int>();
        foreach (var (tenantId, schoolId) in await schedule.DueAsync(ct))
        {
            await using var scope = scopes.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<ITenantContextSetter>().Use(tenantId);
            var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
            string status;
            await unitOfWork.BeginAsync(ct);
            try
            {
                var result = await scope.ServiceProvider.GetRequiredService<ReconciliationService>()
                    .RunAsync(schoolId, RunTriggers.Scheduled, ct);
                status = result.IsSuccess ? result.Value.Status : result.Error.Code;
                await unitOfWork.CommitAsync(ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                await unitOfWork.RollbackAsync(CancellationToken.None);
                status = "error";
            }
            counts[status] = counts.GetValueOrDefault(status) + 1;
        }
        return counts.Count == 0 ? "no school" : string.Join(", ", counts.Select(p => $"{p.Key}={p.Value}"));
    }
}
