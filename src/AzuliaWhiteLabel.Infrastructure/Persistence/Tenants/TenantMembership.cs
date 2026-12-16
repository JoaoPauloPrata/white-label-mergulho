using AzuliaWhiteLabel.Application.Common.Interfaces;
using Dapper;
using Microsoft.Extensions.Caching.Memory;

namespace AzuliaWhiteLabel.Infrastructure.Persistence.Tenants;

internal sealed class TenantMembership(DbSession session, TenantMembershipCache cache) : ITenantMembership
{
    private static readonly TimeSpan Ttl = TimeSpan.FromSeconds(30);

    public async Task<bool> IsMemberAsync(Guid tenantId, Guid userId, CancellationToken ct)
    {
        var key = (tenantId, userId);
        if (cache.Entries.TryGetValue(key, out bool cached))
            return cached;

        const string sql = """
            select exists (select 1 from tenant_members where tenant_id = @TenantId and user_id = @UserId)
                or exists (select 1 from platform_admins where user_id = @UserId);
            """;

        var connection = await session.GetConnectionAsync(ct);
        var isMember = await connection.ExecuteScalarAsync<bool>(new CommandDefinition(
            sql, new { TenantId = tenantId, UserId = userId }, session.Transaction, cancellationToken: ct));

        cache.Entries.Set(key, isMember, new MemoryCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = Ttl,
            Size = 1
        });

        return isMember;
    }
}

/// <summary>Bounded (tenant, user) → membership cache.</summary>
internal sealed class TenantMembershipCache : IDisposable
{
    public MemoryCache Entries { get; } = new(new MemoryCacheOptions { SizeLimit = 50_000 });

    public void Dispose() => Entries.Dispose();
}
