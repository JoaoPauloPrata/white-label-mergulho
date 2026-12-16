using AzuliaWhiteLabel.Domain.AccessTokens;

namespace AzuliaWhiteLabel.Application.AccessTokens;

/// <summary>Write side of <see cref="PersonalAccessToken"/>, scoped to the request tenant.</summary>
public interface IPersonalAccessTokenRepository
{
    Task<PersonalAccessToken?> GetAsync(Guid id, CancellationToken ct);
    Task<int> CountActiveAsync(Guid userId, DateTimeOffset now, CancellationToken ct);
    Task AddAsync(PersonalAccessToken token, CancellationToken ct);
    Task UpdateAsync(PersonalAccessToken token, CancellationToken ct);
}

/// <summary>Read side: the tokens of a user on the request tenant, never the hash.</summary>
public interface IPersonalAccessTokenQueries
{
    Task<IReadOnlyList<PersonalAccessTokenDto>> ListAsync(Guid userId, CancellationToken ct);
}

/// <summary>
/// Used by authentication, before the tenant of the request is known: finds an active token by its hash (the
/// secret itself is the lookup key) and records its use.
/// </summary>
public interface IPersonalAccessTokenAuthenticator
{
    Task<AuthenticatedToken?> FindActiveAsync(string tokenHash, DateTimeOffset now, CancellationToken ct);

    /// <summary>Updates the last use, at most once every few minutes per token.</summary>
    Task TouchAsync(Guid tokenId, DateTimeOffset now, CancellationToken ct);
}

public sealed record AuthenticatedToken(Guid TokenId, Guid TenantId, Guid UserId);

/// <param name="Hint">Last characters of the token.</param>
public sealed record PersonalAccessTokenDto(
    Guid Id, string Name, string Hint, DateTimeOffset CreatedAt, DateTimeOffset ExpiresAt, DateTimeOffset? LastUsedAt,
    DateTimeOffset? RevokedAt);

/// <param name="Token">The plain token: returned only here, once.</param>
public sealed record CreatedPersonalAccessTokenDto(Guid Id, string Token, DateTimeOffset ExpiresAt);
