using AzuliaWhiteLabel.Application.Common.Interfaces;
using AzuliaWhiteLabel.Application.Tenants;
using AzuliaWhiteLabel.Domain.Tenants;
using Microsoft.Extensions.DependencyInjection;

namespace AzuliaWhiteLabel.Api.Tests.Infrastructure;

/// <summary>Creates tenants through the real repository, each with a unique host.</summary>
public static class TenantSeeder
{
    public static string UniqueHost() => $"t{Guid.NewGuid():N}.test";

    public static async Task<Tenant> CreateAsync(
        IServiceProvider services, string name, string? host = null, bool suspended = false)
    {
        var now = DateTimeOffset.UtcNow;
        var tenant = Tenant.Create(name, $"s{Guid.NewGuid():N}", host ?? UniqueHost(), now).Value;
        if (suspended)
            tenant.Suspend(now);

        await using var scope = services.CreateAsyncScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var repository = scope.ServiceProvider.GetRequiredService<ITenantRepository>();

        await unitOfWork.BeginAsync(CancellationToken.None);
        await repository.AddAsync(tenant, CancellationToken.None);
        await unitOfWork.CommitAsync(CancellationToken.None);

        return tenant;
    }
}
