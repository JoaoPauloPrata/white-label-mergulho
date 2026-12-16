using System.Security.Cryptography;
using System.Text;
using AzuliaWhiteLabel.Domain.Common;

namespace AzuliaWhiteLabel.Domain.AccessTokens;

public static class AccessTokenErrors
{
    public static readonly Error NameInvalid = Error.Validation("AccessToken.NameInvalid");
    public static readonly Error ValidityInvalid = Error.Validation("AccessToken.ValidityInvalid");
    public static readonly Error LimitReached = Error.BusinessRule("AccessToken.LimitReached");
    public static readonly Error NotFound = Error.NotFound("AccessToken.NotFound");

    /// <summary>Tokens are managed only from a signed-in session, never with another token.</summary>
    public static readonly Error SessionRequired = Error.Forbidden("AccessToken.SessionRequired");
}

/// <summary>
/// Long-lived credential a user issues to let an assistant (MCP client) act as them on one tenant (task 151).
/// It carries no permission of its own: every request is checked like the user's session. Only the SHA-256 of the
/// token is stored; the plain value is shown once. 256 random bits, so a plain hash is enough (no key stretching).
/// </summary>
public sealed class PersonalAccessToken : Entity
{
    public const string Prefix = "azwl_";
    public const int MaxNameLength = 60;
    public const int MaxActivePerUser = 10;
    public static readonly IReadOnlyList<int> AllowedValidityDays = [7, 30, 90, 365];

    private PersonalAccessToken() { }

    public Guid TenantId { get; private set; }
    public Guid UserId { get; private set; }
    public string Name { get; private set; } = null!;
    public string TokenHash { get; private set; } = null!;

    /// <summary>Last characters of the token, to tell tokens apart in the list.</summary>
    public string Hint { get; private set; } = null!;

    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }
    public DateTimeOffset? LastUsedAt { get; private set; }
    public DateTimeOffset? RevokedAt { get; private set; }

    public static Result<(PersonalAccessToken Token, string Plain)> Issue(
        Guid tenantId, Guid userId, string? name, int validityDays, DateTimeOffset now)
    {
        var trimmed = name?.Trim() ?? string.Empty;
        if (trimmed.Length is 0 or > MaxNameLength || trimmed.IndexOfAny(['<', '>', '{', '}']) >= 0)
            return Result.Failure<(PersonalAccessToken, string)>(AccessTokenErrors.NameInvalid);
        if (!AllowedValidityDays.Contains(validityDays))
            return Result.Failure<(PersonalAccessToken, string)>(AccessTokenErrors.ValidityInvalid);

        var plain = Prefix + Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');

        var token = new PersonalAccessToken
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenantId,
            UserId = userId,
            Name = trimmed,
            TokenHash = Hash(plain),
            Hint = plain[^4..],
            CreatedAt = now,
            ExpiresAt = now.AddDays(validityDays)
        };
        return Result.Success((token, plain));
    }

    // Persistence only.
    public static PersonalAccessToken Restore(Guid id, Guid tenantId, Guid userId, string name, string tokenHash, string hint,
        DateTimeOffset createdAt, DateTimeOffset expiresAt, DateTimeOffset? lastUsedAt, DateTimeOffset? revokedAt) => new()
    {
        Id = id, TenantId = tenantId, UserId = userId, Name = name, TokenHash = tokenHash, Hint = hint,
        CreatedAt = createdAt, ExpiresAt = expiresAt, LastUsedAt = lastUsedAt, RevokedAt = revokedAt
    };

    public bool IsActive(DateTimeOffset now) => RevokedAt is null && now < ExpiresAt;

    /// <summary>Idempotent: revoking a revoked token keeps the first date.</summary>
    public void Revoke(DateTimeOffset now) => RevokedAt ??= now;

    /// <summary>Whether a bearer value has the shape of a personal token (and not of a session JWT).</summary>
    public static bool LooksLikeToken(string? value) => value is not null && value.StartsWith(Prefix, StringComparison.Ordinal);

    public static string Hash(string plain) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(plain)));
}
