using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace AzuliaWhiteLabel.Api.Tests.Infrastructure;

/// <summary>
/// Issues tokens shaped like Supabase Auth access tokens (ES256, aud "authenticated", sub = user id),
/// signed with a key that only the test API trusts (see <see cref="ApiFactory"/>).
/// </summary>
public static class TestAuth
{
    public const string Issuer = "https://auth.test.local/auth/v1";
    public const string Audience = "authenticated";

    public static readonly ECDsaSecurityKey SigningKey = new(ECDsa.Create(ECCurve.NamedCurves.nistP256)) { KeyId = "test-key" };

    public static string TokenFor(
        Guid userId,
        string? email = null,
        DateTime? expires = null,
        string audience = Audience,
        SecurityKey? signingKey = null)
    {
        var now = DateTime.UtcNow;
        var claims = new List<Claim> { new("sub", userId.ToString()), new("role", "authenticated") };
        if (email is not null)
            claims.Add(new Claim("email", email));

        var exp = expires ?? now.AddHours(1);
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = Issuer,
            Audience = audience,
            Subject = new ClaimsIdentity(claims),
            IssuedAt = exp < now ? exp.AddHours(-1) : now,
            NotBefore = exp < now ? exp.AddHours(-1) : now,
            Expires = exp,
            SigningCredentials = new SigningCredentials(signingKey ?? SigningKey, SecurityAlgorithms.EcdsaSha256)
        });
    }
}
