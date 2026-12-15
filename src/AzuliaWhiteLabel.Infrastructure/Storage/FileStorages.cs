using System.Net.Http.Headers;
using AzuliaWhiteLabel.Application.Common.Interfaces;

namespace AzuliaWhiteLabel.Infrastructure.Storage;

/// <summary>Development and tests: files on local disk under <c>Storage:LocalRoot</c>.</summary>
internal sealed class LocalFileStorage(string root) : IFileStorage
{
    private const string TypeSuffix = ".content-type";

    public async Task SaveAsync(string path, Stream content, string contentType, CancellationToken ct)
    {
        var full = Resolve(path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        await using (var file = File.Create(full))
            await content.CopyToAsync(file, ct);
        await File.WriteAllTextAsync(full + TypeSuffix, contentType, ct);
    }

    public async Task<StoredFile?> OpenAsync(string path, CancellationToken ct)
    {
        var full = Resolve(path);
        if (!File.Exists(full)) return null;
        var contentType = File.Exists(full + TypeSuffix)
            ? await File.ReadAllTextAsync(full + TypeSuffix, ct)
            : "application/octet-stream";
        return new StoredFile(File.OpenRead(full), contentType);
    }

    public Task DeleteAsync(string path, CancellationToken ct)
    {
        var full = Resolve(path);
        File.Delete(full);
        File.Delete(full + TypeSuffix);
        return Task.CompletedTask;
    }

    // Paths are built by the application, but never let one escape the root.
    private string Resolve(string path)
    {
        var full = Path.GetFullPath(Path.Combine(root, path));
        if (!full.StartsWith(Path.GetFullPath(root), StringComparison.Ordinal))
            throw new InvalidOperationException("Storage path outside the root.");
        return full;
    }
}

/// <summary>
/// Production: a private Supabase Storage bucket, reached with the service key (server only). Nothing is public;
/// the API streams files to the browser.
/// </summary>
internal sealed class SupabaseFileStorage(HttpClient http, string bucket) : IFileStorage
{
    public async Task SaveAsync(string path, Stream content, string contentType, CancellationToken ct)
    {
        using var body = new StreamContent(content);
        body.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        using var request = new HttpRequestMessage(HttpMethod.Post, $"object/{bucket}/{path}") { Content = body };
        request.Headers.Add("x-upsert", "true");
        using var response = await http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
    }

    public async Task<StoredFile?> OpenAsync(string path, CancellationToken ct)
    {
        var response = await http.GetAsync($"object/authenticated/{bucket}/{path}", HttpCompletionOption.ResponseHeadersRead, ct);
        if (response.StatusCode is System.Net.HttpStatusCode.NotFound or System.Net.HttpStatusCode.BadRequest)
        {
            response.Dispose();
            return null;
        }

        response.EnsureSuccessStatusCode();
        return new StoredFile(await response.Content.ReadAsStreamAsync(ct),
            response.Content.Headers.ContentType?.MediaType ?? "application/octet-stream");
    }

    public async Task DeleteAsync(string path, CancellationToken ct)
    {
        using var response = await http.DeleteAsync($"object/{bucket}/{path}", ct);
        if (response.StatusCode != System.Net.HttpStatusCode.NotFound)
            response.EnsureSuccessStatusCode();
    }
}
