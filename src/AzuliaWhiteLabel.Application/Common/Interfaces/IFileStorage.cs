namespace AzuliaWhiteLabel.Application.Common.Interfaces;

/// <summary>
/// Private file storage (Supabase Storage in production, local disk in development and tests). Paths are
/// always built by the application and prefixed by the tenant id; nothing is publicly addressable, files are
/// served through the API.
/// </summary>
public interface IFileStorage
{
    Task SaveAsync(string path, Stream content, string contentType, CancellationToken ct);

    /// <summary>Null when the file does not exist.</summary>
    Task<StoredFile?> OpenAsync(string path, CancellationToken ct);

    Task DeleteAsync(string path, CancellationToken ct);
}

public sealed record StoredFile(Stream Content, string ContentType);
