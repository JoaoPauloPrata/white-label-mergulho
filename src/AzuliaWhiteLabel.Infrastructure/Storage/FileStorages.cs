using System.Net;
using Amazon.S3;
using Amazon.S3.Model;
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
/// Production: a private Cloudflare R2 bucket reached through its S3 API with an access key (server only). Nothing is
/// public; the API streams files to the browser.
/// </summary>
internal sealed class R2FileStorage(IAmazonS3 s3, string bucket, bool signPayload) : IFileStorage
{
    public async Task SaveAsync(string path, Stream content, string contentType, CancellationToken ct)
    {
        // The S3 API needs the length up front; uploads are small (images and PDFs of a few MB).
        Stream body = content;
        if (!content.CanSeek)
        {
            var buffer = new MemoryStream();
            await content.CopyToAsync(buffer, ct);
            buffer.Position = 0;
            body = buffer;
        }

        await using (body == content ? null : body)
        {
            await s3.PutObjectAsync(new PutObjectRequest
            {
                BucketName = bucket,
                Key = path,
                InputStream = body,
                AutoCloseStream = false,
                ContentType = contentType,
                // Over HTTPS the TLS channel already protects the body; R2 recommends skipping the payload hash.
                DisablePayloadSigning = !signPayload,
            }, ct);
        }
    }

    public async Task<StoredFile?> OpenAsync(string path, CancellationToken ct)
    {
        try
        {
            var response = await s3.GetObjectAsync(bucket, path, ct);
            return new StoredFile(response.ResponseStream, response.Headers.ContentType ?? "application/octet-stream");
        }
        catch (AmazonS3Exception e) when (e.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    // Deleting a missing key succeeds on the S3 API.
    public Task DeleteAsync(string path, CancellationToken ct) => s3.DeleteObjectAsync(bucket, path, ct);
}
