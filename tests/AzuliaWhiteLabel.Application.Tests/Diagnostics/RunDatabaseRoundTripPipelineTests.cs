using AzuliaWhiteLabel.Application.Common.Interfaces;
using AzuliaWhiteLabel.Application.Diagnostics;
using AzuliaWhiteLabel.Application.Diagnostics.Commands.RunDatabaseRoundTrip;
using AzuliaWhiteLabel.Application.Tests.Fakes;
using Mediator;
using Microsoft.Extensions.DependencyInjection;

namespace AzuliaWhiteLabel.Application.Tests.Diagnostics;

/// <summary>Sends the command through the real Mediator pipeline, with fakes for the infrastructure.</summary>
public class RunDatabaseRoundTripPipelineTests
{
    [Fact]
    public async Task Command_runs_inside_a_transaction_committed_by_the_pipeline()
    {
        var unitOfWork = new FakeUnitOfWork();
        var services = new ServiceCollection()
            .AddApplication()
            .AddScoped<IUnitOfWork>(_ => unitOfWork)
            .AddScoped<IDatabaseProbe>(_ => new FakeProbe(unitOfWork));

        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();

        var result = await scope.ServiceProvider.GetRequiredService<ISender>()
            .Send(new RunDatabaseRoundTripCommand());

        Assert.True(result.IsSuccess);
        Assert.True(result.Value.InTransaction);
        Assert.Equal(["begin", "commit"], unitOfWork.Calls);
    }

    private sealed class FakeProbe(FakeUnitOfWork unitOfWork) : IDatabaseProbe
    {
        public Task<DatabaseRoundTripDto> RoundTripAsync(CancellationToken ct) => Task.FromResult(
            new DatabaseRoundTripDto(unitOfWork.InTransaction, "1", DateTimeOffset.UtcNow, new TimeOnly(8, 0)));
    }
}
