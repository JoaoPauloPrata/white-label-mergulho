using AzuliaWhiteLabel.Application.Common.Interfaces;
using AzuliaWhiteLabel.Application.Tenants;
using AzuliaWhiteLabel.Domain.Common;
using AzuliaWhiteLabel.Domain.Tenants;
using Mediator;

namespace AzuliaWhiteLabel.Application.Platform;

/// <summary>
/// Hosting provider that serves the frontend (Vercel): a custom domain must be registered there so requests reach the
/// platform and a TLS certificate is issued.
/// </summary>
public interface IDomainHosting
{
    /// <summary>Registers the domain. Registering one that is already on the project succeeds.</summary>
    Task<Result> AddAsync(HostName host, CancellationToken ct);

    /// <summary>Asks the provider to check the DNS again and returns what is still missing.</summary>
    Task<Result<DomainHostingStatus>> CheckAsync(HostName host, CancellationToken ct);

    /// <summary>Unregisters the domain. A domain the provider does not know succeeds.</summary>
    Task<Result> RemoveAsync(HostName host, CancellationToken ct);
}

/// <param name="Ready">DNS verified and the certificate can be issued: the domain serves the client.</param>
/// <param name="Records">DNS records the client must create (all of them, also when already in place).</param>
public sealed record DomainHostingStatus(bool Ready, IReadOnlyList<DnsRecordDto> Records);

/// <param name="Type">"CNAME", "A" or "TXT".</param>
/// <param name="Name">Full record name, e.g. "app.escola.com.br".</param>
/// <param name="Purpose">"routing" (points the domain to the platform) or "ownership" (proves the domain is the client's).</param>
public sealed record DnsRecordDto(string Type, string Name, string Value, string Purpose);

public static class DomainHostingErrors
{
    public static readonly Error Unavailable = Error.BusinessRule("DomainHosting.Unavailable");
    public static readonly Error Rejected = Error.Validation("DomainHosting.Rejected");
    public static readonly Error InUseElsewhere = Error.Conflict("DomainHosting.InUseElsewhere");
}

/// <param name="Status">"serving" (platform subdomain or verified domain) or "pending" (waiting for DNS).</param>
public sealed record TenantDomainDto(string Host, bool IsCustom, bool IsPrimary, string Status);

/// <param name="Records">DNS records to create; empty for platform subdomains.</param>
public sealed record CustomDomainStatusDto(string Host, bool Ready, IReadOnlyList<DnsRecordDto> Records);

public sealed record ListTenantDomainsQuery(Guid TenantId) : IQuery<Result<IReadOnlyList<TenantDomainDto>>>;

/// <summary>Registers the client's own domain here and at the hosting provider, and returns the DNS instructions.</summary>
public sealed record AddCustomDomainCommand(Guid TenantId, string Host) : ICommand<Result<CustomDomainStatusDto>>;

/// <summary>Checks the DNS of a custom domain; the first time it is ready, the domain becomes verified.</summary>
public sealed record CheckCustomDomainCommand(Guid TenantId, string Host) : ICommand<Result<CustomDomainStatusDto>>;

/// <summary>Makes a verified host the canonical address: the client's other hosts redirect to it.</summary>
public sealed record SetPrimaryDomainCommand(Guid TenantId, string Host) : ICommand<Result>;

public sealed record RemoveTenantDomainCommand(Guid TenantId, string Host) : ICommand<Result>;

internal sealed class ListTenantDomainsHandler(ITenantRepository tenants)
    : IQueryHandler<ListTenantDomainsQuery, Result<IReadOnlyList<TenantDomainDto>>>
{
    public async ValueTask<Result<IReadOnlyList<TenantDomainDto>>> Handle(ListTenantDomainsQuery query, CancellationToken ct)
    {
        var tenant = await tenants.GetByIdAsync(query.TenantId, ct);
        if (tenant is null) return Result.Failure<IReadOnlyList<TenantDomainDto>>(TenantErrors.NotFound);

        return Result.Success<IReadOnlyList<TenantDomainDto>>(tenant.HostEntries
            .Select(h => new TenantDomainDto(h.Name.Value, h.IsCustom, h.Name == tenant.PrimaryHost,
                h.IsVerified ? "serving" : "pending"))
            .ToList());
    }
}

internal sealed class AddCustomDomainHandler(ITenantRepository tenants, IDomainHosting hosting, TimeProvider clock)
    : ICommandHandler<AddCustomDomainCommand, Result<CustomDomainStatusDto>>
{
    public async ValueTask<Result<CustomDomainStatusDto>> Handle(AddCustomDomainCommand command, CancellationToken ct)
    {
        var tenant = await tenants.GetByIdAsync(command.TenantId, ct);
        if (tenant is null) return Result.Failure<CustomDomainStatusDto>(TenantErrors.NotFound);

        var now = clock.GetUtcNow();
        var host = tenant.AddCustomDomain(command.Host, now);
        if (host.IsFailure) return Result.Failure<CustomDomainStatusDto>(host.Error);
        if (await tenants.HostExistsAsync(host.Value, ct))
            return Result.Failure<CustomDomainStatusDto>(TenantErrors.HostAlreadyRegistered);

        // The provider goes first: if it refuses, nothing is saved. If saving fails afterwards, adding again succeeds,
        // because the provider accepts a domain it already has.
        var added = await hosting.AddAsync(host.Value, ct);
        if (added.IsFailure) return Result.Failure<CustomDomainStatusDto>(added.Error);

        var status = await CustomDomainCheck.RunAsync(tenant, host.Value, hosting, now, ct);
        await tenants.UpdateAsync(tenant, ct);
        return status;
    }
}

internal sealed class CheckCustomDomainHandler(ITenantRepository tenants, IDomainHosting hosting, TimeProvider clock)
    : ICommandHandler<CheckCustomDomainCommand, Result<CustomDomainStatusDto>>
{
    public async ValueTask<Result<CustomDomainStatusDto>> Handle(CheckCustomDomainCommand command, CancellationToken ct)
    {
        var tenant = await tenants.GetByIdAsync(command.TenantId, ct);
        if (tenant is null) return Result.Failure<CustomDomainStatusDto>(TenantErrors.NotFound);

        var entry = CustomDomainCheck.Find(tenant, command.Host);
        if (entry is null) return Result.Failure<CustomDomainStatusDto>(TenantErrors.HostNotFound);
        if (!entry.IsCustom) return Result.Success(new CustomDomainStatusDto(entry.Name.Value, Ready: true, []));

        var status = await CustomDomainCheck.RunAsync(tenant, entry.Name, hosting, clock.GetUtcNow(), ct);
        if (status.IsSuccess) await tenants.UpdateAsync(tenant, ct);
        return status;
    }
}

internal sealed class SetPrimaryDomainHandler(ITenantRepository tenants, TimeProvider clock)
    : ICommandHandler<SetPrimaryDomainCommand, Result>
{
    public async ValueTask<Result> Handle(SetPrimaryDomainCommand command, CancellationToken ct)
    {
        var tenant = await tenants.GetByIdAsync(command.TenantId, ct);
        if (tenant is null) return Result.Failure(TenantErrors.NotFound);

        var entry = CustomDomainCheck.Find(tenant, command.Host);
        if (entry is null) return Result.Failure(TenantErrors.HostNotFound);

        var changed = tenant.SetPrimaryHost(entry.Name, clock.GetUtcNow());
        if (changed.IsFailure) return changed;
        await tenants.UpdateAsync(tenant, ct);
        return Result.Success();
    }
}

internal sealed class RemoveTenantDomainHandler(
    ITenantRepository tenants, IDomainHosting hosting, IAccessCacheInvalidator cache, TimeProvider clock)
    : ICommandHandler<RemoveTenantDomainCommand, Result>
{
    public async ValueTask<Result> Handle(RemoveTenantDomainCommand command, CancellationToken ct)
    {
        var tenant = await tenants.GetByIdAsync(command.TenantId, ct);
        if (tenant is null) return Result.Failure(TenantErrors.NotFound);

        var entry = CustomDomainCheck.Find(tenant, command.Host);
        if (entry is null) return Result.Failure(TenantErrors.HostNotFound);

        var removed = tenant.RemoveHost(entry.Name, clock.GetUtcNow());
        if (removed.IsFailure) return Result.Failure(removed.Error);

        if (removed.Value.IsCustom)
        {
            var unregistered = await hosting.RemoveAsync(removed.Value.Name, ct);
            if (unregistered.IsFailure) return unregistered;
        }

        await tenants.UpdateAsync(tenant, ct);
        cache.Invalidate(); // the removed host stops resolving at once
        return Result.Success();
    }
}

internal static class CustomDomainCheck
{
    public static TenantHost? Find(Tenant tenant, string host)
    {
        var name = HostName.Create(host);
        return name.IsSuccess ? tenant.HostEntries.FirstOrDefault(h => h.Name == name.Value) : null;
    }

    public static async Task<Result<CustomDomainStatusDto>> RunAsync(
        Tenant tenant, HostName host, IDomainHosting hosting, DateTimeOffset now, CancellationToken ct)
    {
        var status = await hosting.CheckAsync(host, ct);
        if (status.IsFailure) return Result.Failure<CustomDomainStatusDto>(status.Error);

        // Verified once, verified for good: a DNS that breaks later is the client's to fix, and the primary flag
        // would otherwise flip back and forth with it.
        if (status.Value.Ready) tenant.MarkHostVerified(host, now);
        return Result.Success(new CustomDomainStatusDto(host.Value, status.Value.Ready, status.Value.Records));
    }
}
