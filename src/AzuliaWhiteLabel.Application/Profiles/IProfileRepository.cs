using AzuliaWhiteLabel.Domain.Common;
using AzuliaWhiteLabel.Domain.Profiles;

namespace AzuliaWhiteLabel.Application.Profiles;

/// <summary>
/// Write side of <see cref="Profile"/>. A profile belongs to the user account, not to a tenant; handlers only
/// reach the profile of the current user or of a member of the request tenant.
/// </summary>
public interface IProfileRepository
{
    Task<Profile?> GetAsync(Guid userId, CancellationToken ct);
    Task<Guid?> FindUserIdByEmailAsync(EmailAddress email, CancellationToken ct);
    Task AddAsync(Profile profile, CancellationToken ct);
    Task UpdateAsync(Profile profile, CancellationToken ct);
}
