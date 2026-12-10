using AzuliaWhiteLabel.Api.Tests.Infrastructure;
using AzuliaWhiteLabel.Application.Common.Interfaces;
using AzuliaWhiteLabel.Application.Tenants;
using AzuliaWhiteLabel.Domain.Tenants;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace AzuliaWhiteLabel.Api.Tests.Tenants;

[Collection(PostgresCollection.Name)]
public sealed class TenantRepositoryTests(PostgresFixture postgres) : IAsyncLifetime
{
    private ApiFactory _factory = null!;

    public Task InitializeAsync()
    {
        _factory = new ApiFactory(postgres);
        return Task.CompletedTask;
    }

    [Fact]
    public async Task Round_trips_the_aggregate_with_hosts_and_status()
    {
        var created = await TenantSeeder.CreateAsync(_factory.Services, "Escola Azul");
        var extraHost = TenantSeeder.UniqueHost();

        await InScopeAsync(async (repository, unitOfWork) =>
        {
            await unitOfWork.BeginAsync(CancellationToken.None);
            var tenant = (await repository.GetByIdAsync(created.Id, CancellationToken.None))!;
            tenant.AddHost(extraHost, DateTimeOffset.UtcNow);
            tenant.Suspend(DateTimeOffset.UtcNow);
            await repository.UpdateAsync(tenant, CancellationToken.None);
            await unitOfWork.CommitAsync(CancellationToken.None);
        });

        await InScopeAsync(async (repository, _) =>
        {
            var loaded = (await repository.GetByIdAsync(created.Id, CancellationToken.None))!;

            Assert.Equal("Escola Azul", loaded.Name);
            Assert.Equal(created.Slug, loaded.Slug);
            Assert.Equal(TenantStatus.Suspended, loaded.Status);
            Assert.Equal(
                created.Hosts.Select(h => h.Value).Append(extraHost).Order(),
                loaded.Hosts.Select(h => h.Value).Order());
            Assert.True(await repository.HostExistsAsync(HostName.Create(extraHost).Value, CancellationToken.None));
        });
    }

    [Fact]
    public async Task A_host_belongs_to_a_single_tenant()
    {
        var first = await TenantSeeder.CreateAsync(_factory.Services, "Primeiro");

        var ex = await Assert.ThrowsAsync<PostgresException>(
            () => TenantSeeder.CreateAsync(_factory.Services, "Segundo", host: first.Hosts[0].Value));

        Assert.Equal(PostgresErrorCodes.UniqueViolation, ex.SqlState);
    }

    [Fact]
    public async Task Unknown_id_returns_null()
    {
        await InScopeAsync(async (repository, _) =>
            Assert.Null(await repository.GetByIdAsync(Guid.NewGuid(), CancellationToken.None)));
    }

    private async Task InScopeAsync(Func<ITenantRepository, IUnitOfWork, Task> action)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        await action(
            scope.ServiceProvider.GetRequiredService<ITenantRepository>(),
            scope.ServiceProvider.GetRequiredService<IUnitOfWork>());
    }

    public async Task DisposeAsync() => await _factory.DisposeAsync();
}
