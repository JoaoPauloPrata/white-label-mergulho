using System.Security.Cryptography;
using System.Text;
using AzuliaWhiteLabel.Application.Common.Interfaces;

namespace AzuliaWhiteLabel.Infrastructure.Storage;

/// <summary>
/// HMAC-SHA256 signed links: <c>/api/files/{base64url(path|expiry)}.{base64url(signature)}</c>. The key comes from
/// <c>Files:SigningKey</c> (shared by every API instance; a secret of the environment).
/// </summary>
internal sealed class SignedFileLinks(byte[] key, TimeProvider clock) : IFileLinks
{
    public string Create(string path, TimeSpan lifetime)
    {
        var expiry = clock.GetUtcNow().Add(lifetime).ToUnixTimeSeconds();
        var payload = Encoding.UTF8.GetBytes($"{path}|{expiry}");
        return $"/api/files/{Base64Url(payload)}.{Base64Url(HMACSHA256.HashData(key, payload))}";
    }

    public string? Read(string token)
    {
        var parts = token.Split('.');
        if (parts.Length != 2) return null;

        byte[] payload, signature;
        try
        {
            payload = FromBase64Url(parts[0]);
            signature = FromBase64Url(parts[1]);
        }
        catch (FormatException)
        {
            return null;
        }

        if (!CryptographicOperations.FixedTimeEquals(HMACSHA256.HashData(key, payload), signature)) return null;

        var text = Encoding.UTF8.GetString(payload);
        var separator = text.LastIndexOf('|');
        if (separator < 0 || !long.TryParse(text[(separator + 1)..], out var expiry)) return null;
        return clock.GetUtcNow().ToUnixTimeSeconds() <= expiry ? text[..separator] : null;
    }

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static byte[] FromBase64Url(string value)
    {
        var padded = value.Replace('-', '+').Replace('_', '/');
        return Convert.FromBase64String(padded + new string('=', (4 - padded.Length % 4) % 4));
    }
}
