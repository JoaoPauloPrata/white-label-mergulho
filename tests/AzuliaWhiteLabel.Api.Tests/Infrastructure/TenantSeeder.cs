using AzuliaWhiteLabel.Application.Common.Interfaces;
using AzuliaWhiteLabel.Application.Tenants;
using AzuliaWhiteLabel.Domain.Tenants;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace AzuliaWhiteLabel.Api.Tests.Infrastructure;

/// <summary>Creates tenants through the real repository, each with a unique host.</summary>
public static class TenantSeeder
{
    public static string UniqueHost() => $"t{Guid.NewGuid():N}.test";

    public static async Task<Tenant> CreateAsync(
        IServiceProvider services, string name, string? host = null, bool suspended = false, string? slug = null)
    {
        var now = DateTimeOffset.UtcNow;
        var tenant = Tenant.Create(name, slug ?? $"s{Guid.NewGuid():N}", host ?? UniqueHost(), now).Value;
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

    /// <summary>
    /// Adds <paramref name="userId"/> as a member of the tenant. Straight SQL: membership is written by
    /// invitations (task 022); this shortcut keeps the authentication tests independent of them.
    /// </summary>
    public static async Task AddMemberAsync(string connectionString, Guid tenantId, Guid userId)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "insert into tenant_members (tenant_id, user_id, created_at, updated_at) values (@t, @u, now(), now())", connection);
        command.Parameters.AddWithValue("t", tenantId);
        command.Parameters.AddWithValue("u", userId);
        await command.ExecuteNonQueryAsync();
    }
}
