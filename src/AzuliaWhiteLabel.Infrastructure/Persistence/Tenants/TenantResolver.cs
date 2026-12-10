using AzuliaWhiteLabel.Application.Tenants;
using AzuliaWhiteLabel.Domain.Tenants;
using Dapper;
using Microsoft.Extensions.Caching.Memory;

namespace AzuliaWhiteLabel.Infrastructure.Persistence.Tenants;

internal sealed class TenantResolver(DbSession session, TenantResolutionCache cache) : ITenantResolver
{
    private static readonly TimeSpan KnownHostTtl = TimeSpan.FromSeconds(30);

    // Unknown hosts are cached too (so random Host headers do not reach the database every time),
    // but briefly, so a newly registered host starts working quickly.
    private static readonly TimeSpan UnknownHostTtl = TimeSpan.FromSeconds(5);

    public async Task<ResolvedTenant?> ResolveAsync(HostName host, CancellationToken ct)
    {
        var key = host.Value;
        if (cache.Entries.TryGetValue(key, out ResolvedTenant? cached))
            return cached;

        var tenant = await LoadAsync(host, ct);

        cache.Entries.Set(key, tenant, new MemoryCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = tenant is null ? UnknownHostTtl : KnownHostTtl,
            Size = 1
        });

        return tenant;
    }

    private async Task<ResolvedTenant?> LoadAsync(HostName host, CancellationToken ct)
    {
        const string sql = """
            select t.id, t.status
            from tenant_hosts h
            join tenants t on t.id = h.tenant_id
            where h.host = @Host;
            """;

        var connection = await session.GetConnectionAsync(ct);
        var row = await connection.QuerySingleOrDefaultAsync<ResolvedRow>(
            new CommandDefinition(sql, new { Host = host.Value }, session.Transaction, cancellationToken: ct));

        return row is null ? null : new ResolvedTenant(row.Id, TenantStatusColumn.Parse(row.Status));
    }

    private sealed record ResolvedRow(Guid Id, string Status);
}

/// <summary>Bounded host → tenant cache, separate from any shared memory cache.</summary>
internal sealed class TenantResolutionCache : IDisposable
{
    public MemoryCache Entries { get; } = new(new MemoryCacheOptions { SizeLimit = 10_000 });

    public void Dispose() => Entries.Dispose();
}
