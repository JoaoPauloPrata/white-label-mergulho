using AzuliaWhiteLabel.Application.Common.Interfaces;

namespace AzuliaWhiteLabel.Application.Tests.Fakes;

internal sealed class FakeUnitOfWork : IUnitOfWork
{
    public List<string> Calls { get; } = [];

    public bool InTransaction { get; private set; }

    public Task BeginAsync(CancellationToken ct)
    {
        Calls.Add("begin");
        InTransaction = true;
        return Task.CompletedTask;
    }

    public Task CommitAsync(CancellationToken ct)
    {
        Calls.Add("commit");
        InTransaction = false;
        return Task.CompletedTask;
    }

    public Task RollbackAsync(CancellationToken ct)
    {
        Calls.Add("rollback");
        InTransaction = false;
        return Task.CompletedTask;
    }
}
