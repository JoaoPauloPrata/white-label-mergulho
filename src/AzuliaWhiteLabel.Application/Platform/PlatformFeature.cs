using System.Text.RegularExpressions;
using AzuliaWhiteLabel.Application.Branding;
using AzuliaWhiteLabel.Application.Classes;
using AzuliaWhiteLabel.Application.Common.Interfaces;
using AzuliaWhiteLabel.Application.Invitations;
using AzuliaWhiteLabel.Application.Invitations.Commands;
using AzuliaWhiteLabel.Application.Schools;
using AzuliaWhiteLabel.Application.Tenants;
using AzuliaWhiteLabel.Domain.Access;
using AzuliaWhiteLabel.Domain.Branding;
using AzuliaWhiteLabel.Domain.Classes;
using AzuliaWhiteLabel.Domain.Common;
using AzuliaWhiteLabel.Domain.Invitations;
using AzuliaWhiteLabel.Domain.Schools;
using AzuliaWhiteLabel.Domain.Tenants;
using Mediator;

namespace AzuliaWhiteLabel.Application.Platform;

/// <summary>Platform operator checks, independent of any tenant.</summary>
public interface IPlatformAdmins
{
    Task<bool> IsPlatformAdminAsync(Guid userId, CancellationToken ct);
}

/// <summary>
/// Lets a platform command work inside a tenant it has just created (provisioning). Only valid on requests that have
/// no tenant of their own (platform endpoints).
/// </summary>
public interface ITenantContextSetter
{
    void Use(Guid tenantId);
}

public interface IPlatformQueries
{
    Task<IReadOnlyList<TenantListItemDto>> ListTenantsAsync(string? search, CancellationToken ct);
    Task<bool> SlugExistsAsync(string slug, CancellationToken ct);
}

/// <param name="Status">"active" or "suspended".</param>
public sealed record TenantListItemDto(
    Guid Id, string Name, string Slug, string Status, IReadOnlyList<string> Hosts, int Schools, int ActiveStudents,
    DateTimeOffset CreatedAt);

/// <param name="InvitationCode">Code for the manager to complete the registration; shown once.</param>
public sealed record ProvisionedTenantDto(Guid TenantId, Guid SchoolId, string Host, string InvitationCode, DateTimeOffset ExpiresAt);

public static class PlatformErrors
{
    public static readonly Error SlugTaken = Error.Conflict("Platform.SlugTaken");
}

public sealed record ListTenantsQuery(string? Search) : IQuery<Result<IReadOnlyList<TenantListItemDto>>>;

/// <summary>
/// Creates a client already usable (task 016): tenant, host, default brand, first school with its holding classes and
/// the invitation of its manager — all in one transaction: a failure leaves nothing behind. The slug is unique, so
/// repeating the request does not duplicate the client.
/// </summary>
public sealed record ProvisionTenantCommand(
    string Name, string Slug, string Host, string SchoolName, string ManagerName, string ManagerEmail)
    : ICommand<Result<ProvisionedTenantDto>>;

public sealed record SetTenantStatusCommand(Guid TenantId, bool Suspended) : ICommand<Result>;

internal sealed class ListTenantsHandler(IPlatformQueries queries) : IQueryHandler<ListTenantsQuery, Result<IReadOnlyList<TenantListItemDto>>>
{
    public async ValueTask<Result<IReadOnlyList<TenantListItemDto>>> Handle(ListTenantsQuery query, CancellationToken ct)
        => Result.Success(await queries.ListTenantsAsync(query.Search, ct));
}

internal sealed partial class ProvisionTenantHandler(
    ITenantRepository tenants, IPlatformQueries queries, ITenantContextSetter tenantContext, ISchoolRepository schools,
    IClassGroupRepository classes, ITenantBrandingRepository branding, IInvitationRepository invitations,
    ICurrentUser user, TimeProvider clock) : ICommandHandler<ProvisionTenantCommand, Result<ProvisionedTenantDto>>
{
    public async ValueTask<Result<ProvisionedTenantDto>> Handle(ProvisionTenantCommand command, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var slug = command.Slug?.Trim().ToLowerInvariant() ?? string.Empty;
        if (await queries.SlugExistsAsync(slug, ct)) return Result.Failure<ProvisionedTenantDto>(PlatformErrors.SlugTaken);

        var tenant = Tenant.Create(command.Name, slug, command.Host, now);
        if (tenant.IsFailure) return Result.Failure<ProvisionedTenantDto>(tenant.Error);
        if (await tenants.HostExistsAsync(tenant.Value.Hosts[0], ct))
            return Result.Failure<ProvisionedTenantDto>(TenantErrors.HostAlreadyRegistered);

        var email = EmailAddress.Create(command.ManagerEmail);
        if (email.IsFailure) return Result.Failure<ProvisionedTenantDto>(email.Error);

        await tenants.AddAsync(tenant.Value, ct);
        tenantContext.Use(tenant.Value.Id);

        var school = School.Create(tenant.Value.Id, command.SchoolName, SchoolAddress.Empty, SchoolKind.Standard, now);
        if (school.IsFailure) return Result.Failure<ProvisionedTenantDto>(school.Error);
        await schools.AddAsync(school.Value, ct);
        foreach (var holding in Enum.GetValues<HoldingKind>())
            await classes.AddAsync(ClassGroup.CreateHolding(tenant.Value.Id, school.Value.Id, holding, now), ct);

        await branding.SaveAsync(TenantBranding.CreateDefault(tenant.Value.Id, now), ct);

        var invitation = Invitation.Create(tenant.Value.Id, email.Value, command.ManagerName, SchoolRole.Manager,
            [school.Value.Id], user.UserId, now);
        if (invitation.IsFailure) return Result.Failure<ProvisionedTenantDto>(invitation.Error);
        await invitations.AddAsync(invitation.Value.Invitation, ct);

        return Result.Success(new ProvisionedTenantDto(tenant.Value.Id, school.Value.Id, tenant.Value.Hosts[0].Value,
            invitation.Value.Code, invitation.Value.Invitation.ExpiresAt));
    }
}

internal sealed class SetTenantStatusHandler(ITenantRepository tenants, IAccessCacheInvalidator cache, TimeProvider clock)
    : ICommandHandler<SetTenantStatusCommand, Result>
{
    public async ValueTask<Result> Handle(SetTenantStatusCommand command, CancellationToken ct)
    {
        var tenant = await tenants.GetByIdAsync(command.TenantId, ct);
        if (tenant is null) return Result.Failure(TenantErrors.NotFound);

        var now = clock.GetUtcNow();
        var changed = command.Suspended ? tenant.Suspend(now) : tenant.Reactivate(now);
        if (changed.IsFailure) return changed;
        await tenants.UpdateAsync(tenant, ct);
        cache.Invalidate();
        return Result.Success();
    }
}
