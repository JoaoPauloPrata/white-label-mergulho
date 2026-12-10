using AzuliaWhiteLabel.Application.Common.Behaviors;
using AzuliaWhiteLabel.Application.Tests.Fakes;
using AzuliaWhiteLabel.Domain.Common;
using Mediator;

namespace AzuliaWhiteLabel.Application.Tests.Common.Behaviors;

public class UnitOfWorkBehaviorTests
{
    public sealed record SampleCommand : ICommand<Result>;

    private readonly FakeUnitOfWork _unitOfWork = new();

    private UnitOfWorkBehavior<SampleCommand, Result> Behavior => new(_unitOfWork);

    [Fact]
    public async Task Commits_on_success()
    {
        await Behavior.Handle(new SampleCommand(),
            (_, _) => ValueTask.FromResult(Result.Success()), CancellationToken.None);

        Assert.Equal(["begin", "commit"], _unitOfWork.Calls);
    }

    [Fact]
    public async Task Rolls_back_on_failed_result()
    {
        await Behavior.Handle(new SampleCommand(),
            (_, _) => ValueTask.FromResult(Result.Failure(Error.Conflict("Sample.Conflict"))), CancellationToken.None);

        Assert.Equal(["begin", "rollback"], _unitOfWork.Calls);
    }

    [Fact]
    public async Task Rolls_back_and_rethrows_on_exception()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await Behavior.Handle(new SampleCommand(),
                (_, _) => throw new InvalidOperationException(), CancellationToken.None));

        Assert.Equal(["begin", "rollback"], _unitOfWork.Calls);
    }
}
