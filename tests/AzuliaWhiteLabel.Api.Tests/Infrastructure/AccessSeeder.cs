using AzuliaWhiteLabel.Api.Tenancy;
using AzuliaWhiteLabel.Application.Classes;
using AzuliaWhiteLabel.Application.Common.Interfaces;
using AzuliaWhiteLabel.Domain.Classes;
using AzuliaWhiteLabel.Application.Members;
using AzuliaWhiteLabel.Application.Schools;
using AzuliaWhiteLabel.Domain.Access;
using AzuliaWhiteLabel.Domain.Members;
using AzuliaWhiteLabel.Domain.Schools;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace AzuliaWhiteLabel.Api.Tests.Infrastructure;

/// <summary>Schools, members and roles written through the real repositories, inside a tenant scope.</summary>
public static class AccessSeeder
{
    /// <summary>Runs <paramref name="work"/> in a committed transaction, as a request of <paramref name="tenantId"/>.</summary>
    public static async Task InTenantAsync(IServiceProvider services, Guid tenantId, Func<IServiceProvider, Task> work)
    {
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<RequestTenantContext>().Set(tenantId);
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        await unitOfWork.BeginAsync(CancellationToken.None);
        await work(scope.ServiceProvider);
        await unitOfWork.CommitAsync(CancellationToken.None);
    }

    public static async Task<School> CreateSchoolAsync(
        IServiceProvider services, Guid tenantId, string? name = null, bool paused = false,
        SchoolKind kind = SchoolKind.Standard)
    {
        var now = DateTimeOffset.UtcNow;
        var school = School.Create(tenantId, name ?? $"Escola {Guid.NewGuid():N}", SchoolAddress.Empty, kind, now).Value;
        if (paused) school.Pause(now);

        await InTenantAsync(services, tenantId, async sp =>
        {
            await sp.GetRequiredService<ISchoolRepository>().AddAsync(school, default);
            foreach (var holding in Enum.GetValues<HoldingKind>())
                await sp.GetRequiredService<IClassGroupRepository>()
                    .AddAsync(ClassGroup.CreateHolding(tenantId, school.Id, holding, DateTimeOffset.UtcNow), default);
        });
        return school;
    }

    /// <summary>Makes <paramref name="userId"/> a member of the tenant (if needed) with <paramref name="role"/> in the school.</summary>
    public static Task AddToSchoolAsync(
        IServiceProvider services, Guid tenantId, Guid userId, Guid schoolId, SchoolRole role, bool seesAllClasses = false)
        => UpdateMemberAsync(services, tenantId, userId,
            member => member.JoinSchool(schoolId, role, seesAllClasses, DateTimeOffset.UtcNow));

    public static Task MakeTenantAdminAsync(IServiceProvider services, Guid tenantId, Guid userId)
        => UpdateMemberAsync(services, tenantId, userId, member => member.SetTenantAdmin(true, DateTimeOffset.UtcNow));

    public static async Task MakePlatformAdminAsync(string connectionString, Guid userId)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "insert into platform_admins (user_id, created_at) values (@u, now()) on conflict do nothing", connection);
        command.Parameters.AddWithValue("u", userId);
        await command.ExecuteNonQueryAsync();
    }

    public static Task PauseSchoolAsync(IServiceProvider services, Guid tenantId, Guid schoolId)
        => InTenantAsync(services, tenantId, async sp =>
        {
            var repository = sp.GetRequiredService<ISchoolRepository>();
            var school = (await repository.GetByIdAsync(schoolId, default))!;
            school.Pause(DateTimeOffset.UtcNow);
            await repository.UpdateAsync(school, default);
        });

    private static Task UpdateMemberAsync(
        IServiceProvider services, Guid tenantId, Guid userId, Action<TenantMember> change)
        => InTenantAsync(services, tenantId, async sp =>
        {
            var repository = sp.GetRequiredService<ITenantMemberRepository>();
            var member = await repository.GetAsync(userId, default);
            var isNew = member is null;
            member ??= TenantMember.Create(tenantId, userId, DateTimeOffset.UtcNow);

            change(member);

            if (isNew) await repository.AddAsync(member, default);
            else await repository.UpdateAsync(member, default);
        });
}
