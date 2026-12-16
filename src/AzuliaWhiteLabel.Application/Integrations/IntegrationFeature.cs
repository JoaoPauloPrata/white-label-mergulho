using AzuliaWhiteLabel.Application.Common.Interfaces;
using AzuliaWhiteLabel.Domain.Common;
using AzuliaWhiteLabel.Domain.Integrations;
using Mediator;

namespace AzuliaWhiteLabel.Application.Integrations;

/// <summary>Vendors a school can connect, with the fields of each credential (task 120).</summary>
public sealed record ListVendorsQuery : IQuery<Result<IReadOnlyList<VendorDto>>>;

/// <summary>Integration of the active school; <c>Vendor</c> is null when the school has none.</summary>
public sealed record GetSchoolIntegrationQuery : IQuery<Result<SchoolIntegrationDto>>;

public sealed record SelectVendorCommand(string Vendor) : ICommand<Result>;

/// <summary>Secret fields sent empty keep the stored value (the screen never has it to send back).</summary>
public sealed record SaveCredentialCommand(IReadOnlyDictionary<string, string?> Fields) : ICommand<Result>;

public sealed record TestConnectionCommand : ICommand<Result<VendorAccountInfo>>;

/// <summary>Modalities/plans of the connected vendor, for the school to pick who is a student (tasks 122–125).</summary>
public sealed record ListVendorCategoriesQuery : IQuery<Result<IReadOnlyList<VendorCategory>>>;

public sealed record UpdateIntegrationSettingsCommand(
    bool ReconciliationEnabled, int? MaxAge, int DeactivationLimitPct, IReadOnlyList<string>? Categories) : ICommand<Result>;

/// <summary>
/// Starts a run in the background and returns its id. Without <paramref name="Apply"/> only the preview: what the run
/// would do, nothing written but the log.
/// </summary>
public sealed record RunReconciliationCommand(bool Apply) : ICommand<Result<Guid>>;

/// <summary>Where a background run is: progress while it goes, the result when it ends.</summary>
public sealed record GetIntegrationRunQuery(Guid RunId) : IQuery<Result<IntegrationRunStateDto>>;

/// <summary>After a blocked run: the school agrees, and the next run applies even above the limit.</summary>
public sealed record ResumeIntegrationCommand : ICommand<Result>;

/// <summary>Disconnects the school: the integration and its credential are deleted; students and links stay.</summary>
public sealed record RemoveIntegrationCommand : ICommand<Result>;

internal sealed class ListVendorsHandler(IVendorConnectors connectors) : IQueryHandler<ListVendorsQuery, Result<IReadOnlyList<VendorDto>>>
{
    public ValueTask<Result<IReadOnlyList<VendorDto>>> Handle(ListVendorsQuery query, CancellationToken ct)
        => ValueTask.FromResult(Result.Success<IReadOnlyList<VendorDto>>(VendorCatalog.Specs
            .Select(s => new VendorDto(VendorCatalog.Code(s.Key), connectors.Find(s.Key) is not null, s.Value.HasTurnstile, s.Value.Fields))
            .ToList()));
}

internal sealed class GetSchoolIntegrationHandler(
    ISchoolIntegrationRepository integrations, IReconciliationStore store, IVendorConnectors connectors, ISchoolScope scope)
    : IQueryHandler<GetSchoolIntegrationQuery, Result<SchoolIntegrationDto>>
{
    public async ValueTask<Result<SchoolIntegrationDto>> Handle(GetSchoolIntegrationQuery query, CancellationToken ct)
    {
        var integration = await integrations.GetAsync(scope.SchoolId, ct);
        if (integration is null)
            return Result.Success(new SchoolIntegrationDto(null, null, null, false, null, new Dictionary<string, string>(),
                new IntegrationSettingsDto(false, null, 10, []), false, []));

        var runs = await store.RecentRunsAsync(scope.SchoolId, 10, ct);
        return Result.Success(new SchoolIntegrationDto(
            VendorCatalog.Code(integration.Vendor), integration.Status == IntegrationStatus.Paused ? "paused" : "active",
            integration.PausedReason, integration.HasCredential, integration.CredentialUpdatedAt,
            await integrations.GetPublicFieldsAsync(scope.SchoolId, ct),
            new IntegrationSettingsDto(integration.ReconciliationEnabled, integration.MaxAge, integration.DeactivationLimitPct,
                integration.Categories),
            connectors.Find(integration.Vendor) is not null,
            runs.Select(r => new IntegrationRunDto(r.Id, r.Trigger, r.Status, r.Listed, r.Created, r.Deactivated, r.Linked,
                r.Unchanged, r.Ignored, r.Message, r.StartedAt)).ToList()));
    }
}

internal sealed class SelectVendorHandler(ISchoolIntegrationRepository integrations, ISchoolScope scope, ITenantContext tenant,
    TimeProvider clock) : ICommandHandler<SelectVendorCommand, Result>
{
    public async ValueTask<Result> Handle(SelectVendorCommand command, CancellationToken ct)
    {
        if (VendorCatalog.Parse(command.Vendor) is not { } vendor) return Result.Failure(IntegrationErrors.VendorInvalid);
        var now = clock.GetUtcNow();
        var integration = await integrations.GetAsync(scope.SchoolId, ct);
        if (integration is null)
        {
            await integrations.SaveAsync(SchoolIntegration.Create(tenant.TenantId, scope.SchoolId, vendor, now), ct);
            return Result.Success();
        }

        var changed = integration.Vendor != vendor;
        var result = integration.ChangeVendor(vendor, changed && await integrations.HasLinksAsync(scope.SchoolId, integration.Vendor, ct), now);
        if (result.IsFailure) return result;
        // Saving without a credential date also drops the stored credential: the old vendor's one is useless (and risky).
        await integrations.SaveAsync(integration, ct);
        return Result.Success();
    }
}

internal sealed class SaveCredentialHandler(
    ISchoolIntegrationRepository integrations, ICredentialProtector protector, ISchoolScope scope, ITenantContext tenant,
    TimeProvider clock) : ICommandHandler<SaveCredentialCommand, Result>
{
    public async ValueTask<Result> Handle(SaveCredentialCommand command, CancellationToken ct)
    {
        var integration = await integrations.GetAsync(scope.SchoolId, ct);
        if (integration is null) return Result.Failure(IntegrationErrors.NotConfigured);
        if (!protector.IsConfigured) return Result.Failure(IntegrationErrors.CredentialKeyMissing);

        var previous = integration.HasCredential && await integrations.GetCredentialAsync(scope.SchoolId, ct) is { Length: > 0 } data
            ? protector.Unprotect(data, tenant.TenantId, scope.SchoolId, integration.Vendor)
            : null;

        var fields = new Dictionary<string, string>();
        foreach (var field in VendorCatalog.Specs[integration.Vendor].Fields)
        {
            var value = command.Fields.TryGetValue(field.Key, out var sent) ? sent?.Trim() ?? "" : "";
            if (value.Length == 0 && field.Secret && previous is not null) value = previous[field.Key];
            if (value.Length > 500) return Result.Failure(IntegrationErrors.CredentialFieldMissing);
            if (value.Length == 0)
            {
                if (field.Required) return Result.Failure(IntegrationErrors.CredentialFieldMissing);
                continue;
            }
            if (!field.Accepts(value))
                return Result.Failure(field.Kind == "url" ? IntegrationErrors.HostNotAllowed : IntegrationErrors.CredentialFieldMissing);
            fields[field.Key] = field.Kind == "url" ? new Uri(value).GetLeftPart(UriPartial.Authority).ToLowerInvariant() : value;
        }

        var credential = new VendorCredential(fields);
        var publicFields = VendorCatalog.Specs[integration.Vendor].Fields
            .Where(f => !f.Secret && fields.ContainsKey(f.Key)).ToDictionary(f => f.Key, f => fields[f.Key]);
        await integrations.SaveCredentialAsync(scope.SchoolId,
            protector.Protect(credential, tenant.TenantId, scope.SchoolId, integration.Vendor), publicFields, ct);
        integration.CredentialSaved(clock.GetUtcNow());
        await integrations.SaveAsync(integration, ct);
        return Result.Success();
    }
}

internal sealed class TestConnectionHandler(
    ISchoolIntegrationRepository integrations, ReconciliationService service, IVendorConnectors connectors, ISchoolScope scope)
    : ICommandHandler<TestConnectionCommand, Result<VendorAccountInfo>>
{
    public async ValueTask<Result<VendorAccountInfo>> Handle(TestConnectionCommand command, CancellationToken ct)
    {
        var connected = await ConnectedVendor.LoadAsync(integrations, service, connectors, scope.SchoolId, ct);
        if (connected.IsFailure) return Result.Failure<VendorAccountInfo>(connected.Error);
        return await connected.Value.Connector.TestAsync(connected.Value.Credential, ct);
    }
}

internal sealed class ListVendorCategoriesHandler(
    ISchoolIntegrationRepository integrations, ReconciliationService service, IVendorConnectors connectors, ISchoolScope scope)
    : IQueryHandler<ListVendorCategoriesQuery, Result<IReadOnlyList<VendorCategory>>>
{
    public async ValueTask<Result<IReadOnlyList<VendorCategory>>> Handle(ListVendorCategoriesQuery query, CancellationToken ct)
    {
        var connected = await ConnectedVendor.LoadAsync(integrations, service, connectors, scope.SchoolId, ct);
        if (connected.IsFailure) return Result.Failure<IReadOnlyList<VendorCategory>>(connected.Error);
        return await connected.Value.Connector.ListCategoriesAsync(connected.Value.Credential, ct);
    }
}

/// <summary>The connector and the decrypted credential of the school's vendor, for a call made right now.</summary>
internal static class ConnectedVendor
{
    public static async Task<Result<(IVendorConnector Connector, VendorCredential Credential)>> LoadAsync(
        ISchoolIntegrationRepository integrations, ReconciliationService service, IVendorConnectors connectors, Guid schoolId,
        CancellationToken ct)
    {
        var integration = await integrations.GetAsync(schoolId, ct);
        if (integration is null) return Result.Failure<(IVendorConnector, VendorCredential)>(IntegrationErrors.NotConfigured);
        var credential = await service.LoadCredentialAsync(integration, ct);
        if (credential.IsFailure) return Result.Failure<(IVendorConnector, VendorCredential)>(credential.Error);
        if (connectors.Find(integration.Vendor) is not { } connector)
            return Result.Failure<(IVendorConnector, VendorCredential)>(IntegrationErrors.ConnectorUnavailable);
        return Result.Success((connector, credential.Value));
    }
}

internal sealed class UpdateIntegrationSettingsHandler(ISchoolIntegrationRepository integrations, ISchoolScope scope, TimeProvider clock)
    : ICommandHandler<UpdateIntegrationSettingsCommand, Result>
{
    public async ValueTask<Result> Handle(UpdateIntegrationSettingsCommand command, CancellationToken ct)
    {
        var integration = await integrations.GetAsync(scope.SchoolId, ct);
        if (integration is null) return Result.Failure(IntegrationErrors.NotConfigured);
        var result = integration.UpdateSettings(command.ReconciliationEnabled, command.MaxAge, command.DeactivationLimitPct,
            command.Categories ?? [], clock.GetUtcNow());
        if (result.IsFailure) return result;
        await integrations.SaveAsync(integration, ct);
        return Result.Success();
    }
}

internal sealed class RunReconciliationHandler(
    ISchoolIntegrationRepository integrations, IVendorConnectors connectors, IIntegrationRuns runs, ISchoolScope scope,
    ITenantContext tenant) : ICommandHandler<RunReconciliationCommand, Result<Guid>>
{
    public async ValueTask<Result<Guid>> Handle(RunReconciliationCommand command, CancellationToken ct)
    {
        // What can be told right away is told right away; the rest is the outcome of the run.
        var integration = await integrations.GetAsync(scope.SchoolId, ct);
        if (integration is null) return Result.Failure<Guid>(IntegrationErrors.NotConfigured);
        if (command.Apply && integration.Status == IntegrationStatus.Paused) return Result.Failure<Guid>(IntegrationErrors.Paused);
        if (!integration.HasCredential) return Result.Failure<Guid>(IntegrationErrors.CredentialMissing);
        if (integration.Categories.Count == 0) return Result.Failure<Guid>(IntegrationErrors.CategoriesRequired);
        if (connectors.Find(integration.Vendor) is null) return Result.Failure<Guid>(IntegrationErrors.ConnectorUnavailable);
        return runs.Start(tenant.TenantId, scope.SchoolId, command.Apply ? RunTriggers.Manual : RunTriggers.Preview);
    }
}

internal sealed class GetIntegrationRunHandler(IIntegrationRuns runs, ISchoolScope scope, ITenantContext tenant)
    : IQueryHandler<GetIntegrationRunQuery, Result<IntegrationRunStateDto>>
{
    public ValueTask<Result<IntegrationRunStateDto>> Handle(GetIntegrationRunQuery query, CancellationToken ct)
        => ValueTask.FromResult(runs.Find(tenant.TenantId, scope.SchoolId, query.RunId) is { } run
            ? Result.Success(run)
            : Result.Failure<IntegrationRunStateDto>(IntegrationErrors.RunNotFound));
}

internal sealed class ResumeIntegrationHandler(ISchoolIntegrationRepository integrations, ISchoolScope scope, TimeProvider clock)
    : ICommandHandler<ResumeIntegrationCommand, Result>
{
    public async ValueTask<Result> Handle(ResumeIntegrationCommand command, CancellationToken ct)
    {
        var integration = await integrations.GetAsync(scope.SchoolId, ct);
        if (integration is null) return Result.Failure(IntegrationErrors.NotConfigured);
        var result = integration.Resume(clock.GetUtcNow());
        if (result.IsFailure) return result;
        await integrations.SaveAsync(integration, ct);
        return Result.Success();
    }
}

internal sealed class RemoveIntegrationHandler(ISchoolIntegrationRepository integrations, ISchoolScope scope)
    : ICommandHandler<RemoveIntegrationCommand, Result>
{
    public async ValueTask<Result> Handle(RemoveIntegrationCommand command, CancellationToken ct)
    {
        if (await integrations.GetAsync(scope.SchoolId, ct) is null) return Result.Failure(IntegrationErrors.NotConfigured);
        await integrations.DeleteAsync(scope.SchoolId, ct);
        return Result.Success();
    }
}
