using AzuliaWhiteLabel.Application.AccessTokens;
using AzuliaWhiteLabel.Application.Common.Interfaces;
using AzuliaWhiteLabel.Domain.AccessTokens;
using Dapper;

namespace AzuliaWhiteLabel.Infrastructure.Persistence.AccessTokens;

internal sealed class PersonalAccessTokenRepository(DbSession session, ITenantContext tenant) : IPersonalAccessTokenRepository
{
    public async Task<PersonalAccessToken?> GetAsync(Guid id, CancellationToken ct)
    {
        const string sql = """
            select id, tenant_id, user_id, name, token_hash, hint, created_at, expires_at, last_used_at, revoked_at
            from personal_access_tokens where tenant_id = @TenantId and id = @Id;
            """;
        var connection = await session.GetConnectionAsync(ct);
        var row = await connection.QuerySingleOrDefaultAsync<TokenRow>(new CommandDefinition(
            sql, new { tenant.TenantId, Id = id }, session.Transaction, cancellationToken: ct));
        return row is null
            ? null
            : PersonalAccessToken.Restore(row.Id, row.TenantId, row.UserId, row.Name, row.TokenHash, row.Hint, row.CreatedAt,
                row.ExpiresAt, row.LastUsedAt, row.RevokedAt);
    }

    public async Task<int> CountActiveAsync(Guid userId, DateTimeOffset now, CancellationToken ct)
    {
        const string sql = """
            select count(*)::int from personal_access_tokens
            where tenant_id = @TenantId and user_id = @UserId and revoked_at is null and expires_at > @Now;
            """;
        var connection = await session.GetConnectionAsync(ct);
        return await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            sql, new { tenant.TenantId, UserId = userId, Now = now }, session.Transaction, cancellationToken: ct));
    }

    public async Task AddAsync(PersonalAccessToken token, CancellationToken ct)
    {
        const string sql = """
            insert into personal_access_tokens
                (id, tenant_id, user_id, name, token_hash, hint, created_at, expires_at, last_used_at, revoked_at)
            values (@Id, @TenantId, @UserId, @Name, @TokenHash, @Hint, @CreatedAt, @ExpiresAt, @LastUsedAt, @RevokedAt);
            """;
        var connection = await session.GetConnectionAsync(ct);
        await connection.ExecuteAsync(new CommandDefinition(sql, Row(token), session.Transaction, cancellationToken: ct));
    }

    public async Task UpdateAsync(PersonalAccessToken token, CancellationToken ct)
    {
        const string sql = """
            update personal_access_tokens set revoked_at = @RevokedAt
            where tenant_id = @TenantId and id = @Id;
            """;
        var connection = await session.GetConnectionAsync(ct);
        await connection.ExecuteAsync(new CommandDefinition(sql, Row(token), session.Transaction, cancellationToken: ct));
    }

    private object Row(PersonalAccessToken t)
    {
        if (t.TenantId != tenant.TenantId)
            throw new InvalidOperationException("The token belongs to another tenant.");

        return new
        {
            t.Id, t.TenantId, t.UserId, t.Name, t.TokenHash, t.Hint, t.CreatedAt, t.ExpiresAt, t.LastUsedAt, t.RevokedAt
        };
    }

    private sealed record TokenRow(Guid Id, Guid TenantId, Guid UserId, string Name, string TokenHash, string Hint,
        DateTimeOffset CreatedAt, DateTimeOffset ExpiresAt, DateTimeOffset? LastUsedAt, DateTimeOffset? RevokedAt);
}

internal sealed class PersonalAccessTokenQueries(DbSession session, ITenantContext tenant) : IPersonalAccessTokenQueries
{
    public async Task<IReadOnlyList<PersonalAccessTokenDto>> ListAsync(Guid userId, CancellationToken ct)
    {
        const string sql = """
            select id, name, hint, created_at, expires_at, last_used_at, revoked_at
            from personal_access_tokens
            where tenant_id = @TenantId and user_id = @UserId
            order by created_at desc;
            """;
        var connection = await session.GetConnectionAsync(ct);
        return (await connection.QueryAsync<PersonalAccessTokenDto>(new CommandDefinition(
            sql, new { tenant.TenantId, UserId = userId }, session.Transaction, cancellationToken: ct))).AsList();
    }
}

/// <summary>
/// No tenant filter on purpose: it runs during authentication, before the tenant is resolved, and the key is the
/// hash of a 256-bit secret. The tenant of the token is returned and checked against the request host afterwards.
/// </summary>
internal sealed class PersonalAccessTokenAuthenticator(DbSession session) : IPersonalAccessTokenAuthenticator
{
    private static readonly TimeSpan TouchInterval = TimeSpan.FromMinutes(5);

    public async Task<AuthenticatedToken?> FindActiveAsync(string tokenHash, DateTimeOffset now, CancellationToken ct)
    {
        const string sql = """
            select id as token_id, tenant_id, user_id from personal_access_tokens
            where token_hash = @TokenHash and revoked_at is null and expires_at > @Now;
            """;
        var connection = await session.GetConnectionAsync(ct);
        return await connection.QuerySingleOrDefaultAsync<AuthenticatedToken>(new CommandDefinition(
            sql, new { TokenHash = tokenHash, Now = now }, session.Transaction, cancellationToken: ct));
    }

    public async Task TouchAsync(Guid tokenId, DateTimeOffset now, CancellationToken ct)
    {
        const string sql = """
            update personal_access_tokens set last_used_at = @Now
            where id = @Id and (last_used_at is null or last_used_at < @Threshold);
            """;
        var connection = await session.GetConnectionAsync(ct);
        await connection.ExecuteAsync(new CommandDefinition(
            sql, new { Id = tokenId, Now = now, Threshold = now - TouchInterval }, session.Transaction, cancellationToken: ct));
    }
}
