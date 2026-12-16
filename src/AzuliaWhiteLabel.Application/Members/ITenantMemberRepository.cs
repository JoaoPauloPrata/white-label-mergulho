using AzuliaWhiteLabel.Domain.Members;

namespace AzuliaWhiteLabel.Application.Members;

/// <summary>Write side of <see cref="TenantMember"/> (with its school memberships), in the request tenant.</summary>
public interface ITenantMemberRepository
{
    Task<TenantMember?> GetAsync(Guid userId, CancellationToken ct);
    Task AddAsync(TenantMember member, CancellationToken ct);
    Task UpdateAsync(TenantMember member, CancellationToken ct);
}
