using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AzuliaWhiteLabel.Application.Integrations;
using AzuliaWhiteLabel.Domain.Integrations;

namespace AzuliaWhiteLabel.Infrastructure.Integrations;

/// <summary>
/// AES-256-GCM with a key that lives only in the API's environment (Integrations:CredentialKey), so a database dump or
/// a leaked backup carries no usable credential (Azulia R1, SEG-15). The tenant, school and vendor are the associated
/// data: a ciphertext copied to another school or vendor does not decrypt. Layout: version (1) | nonce (12) | tag (16) | data.
/// </summary>
internal sealed class CredentialProtector : ICredentialProtector
{
    private const byte Version = 1;
    private readonly byte[]? _key;

    /// <param name="secret">Any long random text; the AES key is its SHA-256. Null or empty: credentials cannot be saved.</param>
    public CredentialProtector(string? secret)
        => _key = string.IsNullOrWhiteSpace(secret) ? null : SHA256.HashData(Encoding.UTF8.GetBytes(secret));

    public bool IsConfigured => _key is not null;

    public byte[] Protect(VendorCredential credential, Guid tenantId, Guid schoolId, IntegrationVendor vendor)
    {
        var plain = JsonSerializer.SerializeToUtf8Bytes(credential.Fields);
        var output = new byte[1 + 12 + 16 + plain.Length];
        output[0] = Version;
        var nonce = output.AsSpan(1, 12);
        RandomNumberGenerator.Fill(nonce);
        using var aes = new AesGcm(Key, 16);
        aes.Encrypt(nonce, plain, output.AsSpan(29), output.AsSpan(13, 16), Context(tenantId, schoolId, vendor));
        CryptographicOperations.ZeroMemory(plain);
        return output;
    }

    public VendorCredential Unprotect(byte[] protectedData, Guid tenantId, Guid schoolId, IntegrationVendor vendor)
    {
        if (protectedData.Length < 29 || protectedData[0] != Version)
            throw new CryptographicException("Unknown credential format.");
        var plain = new byte[protectedData.Length - 29];
        using var aes = new AesGcm(Key, 16);
        aes.Decrypt(protectedData.AsSpan(1, 12), protectedData.AsSpan(29), protectedData.AsSpan(13, 16), plain,
            Context(tenantId, schoolId, vendor));
        var fields = JsonSerializer.Deserialize<Dictionary<string, string>>(plain) ?? [];
        CryptographicOperations.ZeroMemory(plain);
        return new VendorCredential(fields);
    }

    private byte[] Key => _key ?? throw new InvalidOperationException("Integrations:CredentialKey is not configured.");

    private static byte[] Context(Guid tenantId, Guid schoolId, IntegrationVendor vendor)
        => Encoding.UTF8.GetBytes($"{tenantId:N}|{schoolId:N}|{vendor}");
}

/// <summary>Connectors registered in the container (one per vendor, tasks 122–125); the last registration wins (test fakes).</summary>
internal sealed class VendorConnectors(IEnumerable<IVendorConnector> connectors) : IVendorConnectors
{
    private readonly Dictionary<IntegrationVendor, IVendorConnector> _byVendor =
        connectors.GroupBy(c => c.Vendor).ToDictionary(g => g.Key, g => g.Last());

    public IVendorConnector? Find(IntegrationVendor vendor) => _byVendor.GetValueOrDefault(vendor);
}
