namespace AzuliaWhiteLabel.Application.Common.Interfaces;

/// <summary>
/// Transaction of the current request. Driven by <c>UnitOfWorkBehavior</c>; handlers never call it.
/// </summary>
public interface IUnitOfWork
{
    Task BeginAsync(CancellationToken ct);
    Task CommitAsync(CancellationToken ct);
    Task RollbackAsync(CancellationToken ct);
}
