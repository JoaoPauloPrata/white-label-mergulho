namespace AzuliaWhiteLabel.Application.Access;

public interface IAccessQueries
{
    /// <summary>Access of <paramref name="userId"/> in the request tenant (paused schools included, flagged).</summary>
    Task<UserAccess> GetUserAccessAsync(Guid userId, CancellationToken ct);
}
