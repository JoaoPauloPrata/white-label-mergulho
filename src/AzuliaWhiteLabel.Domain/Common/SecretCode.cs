using System.Security.Cryptography;
using System.Text;

namespace AzuliaWhiteLabel.Domain.Common;

/// <summary>
/// One-time codes handed from a person to another (invitation, password reset). Only the hash is stored
/// (guide 06 R1); the plain code is shown once, when issued. 8 characters from an alphabet without look-alikes
/// (no 0/O, 1/I/L): about 40 bits, enough with expiry, single use and rate limiting.
/// </summary>
public static class SecretCode
{
    private const string Alphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";
    private const int Length = 8;

    public static (string Plain, string Hash) Generate()
    {
        var chars = new char[Length];
        for (var i = 0; i < Length; i++)
            chars[i] = Alphabet[RandomNumberGenerator.GetInt32(Alphabet.Length)];

        var plain = new string(chars);
        return (plain, Hash(plain));
    }

    /// <summary>Hash of a code typed by a person: case, spaces and hyphens do not matter.</summary>
    public static string Hash(string code)
    {
        var normalized = new string((code ?? string.Empty).Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(normalized)));
    }

    /// <summary>Constant-time comparison of a typed code with a stored hash.</summary>
    public static bool Matches(string code, string hash)
        => CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(Hash(code)), Encoding.ASCII.GetBytes(hash));
}
