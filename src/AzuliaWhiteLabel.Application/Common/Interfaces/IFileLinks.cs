namespace AzuliaWhiteLabel.Application.Common.Interfaces;

/// <summary>
/// Temporary links to private files (wall images, PDFs): a signed, expiring URL served by the API. Images in
/// <c>&lt;img&gt;</c> tags cannot send the bearer token, so the signature is the authorization; it is short-lived and
/// only opens on the host of the tenant that owns the file (the path starts with the tenant id).
/// </summary>
public interface IFileLinks
{
    /// <summary>Same-origin URL valid for <paramref name="lifetime"/>.</summary>
    string Create(string path, TimeSpan lifetime);

    /// <summary>The path of a valid, unexpired token; null otherwise.</summary>
    string? Read(string token);
}
