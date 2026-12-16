using System.Net;
using System.Net.Sockets;
using ModelContextProtocol;

namespace AzuliaWhiteLabel.Api.Mcp;

/// <summary>
/// Downloads an image a user points to (e.g. a logo URL) for <c>upload_brand_asset</c>. The server makes the request,
/// so it must not become a door into private networks (SSRF): HTTPS only, and the address is checked at connect time
/// (after DNS, on every redirect), refusing loopback, private, link-local and other non-public ranges.
/// </summary>
internal sealed class SafeImageDownloader(IHttpClientFactory clients)
{
    public const string ClientName = "mcp-image-download";
    public const long MaxBytes = 6 * 1024 * 1024;

    public async Task<(byte[] Bytes, string FileName)> DownloadAsync(string url, CancellationToken ct)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            throw new McpException("A URL da imagem precisa começar com https://.");

        using var response = await SendAsync(uri, ct);
        if (!response.IsSuccessStatusCode)
            throw new McpException($"Não foi possível baixar a imagem (HTTP {(int)response.StatusCode}).");
        if (response.Content.Headers.ContentLength > MaxBytes)
            throw new McpException("Imagem grande demais (até 6 MB).");

        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await stream.ReadAsync(chunk, ct)) > 0)
        {
            if (buffer.Length + read > MaxBytes) throw new McpException("Imagem grande demais (até 6 MB).");
            buffer.Write(chunk, 0, read);
        }

        var name = Path.GetFileName(uri.AbsolutePath);
        return (buffer.ToArray(), string.IsNullOrWhiteSpace(name) ? "image" : name);
    }

    private async Task<HttpResponseMessage> SendAsync(Uri uri, CancellationToken ct)
    {
        try
        {
            return await clients.CreateClient(ClientName).GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, ct);
        }
        catch (HttpRequestException e) when (e.InnerException is BlockedAddressException)
        {
            throw new McpException("Endereço da imagem não permitido: use uma URL pública.");
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            throw new McpException("Não foi possível baixar a imagem.");
        }
    }

    public static SocketsHttpHandler CreateHandler() => new()
    {
        AllowAutoRedirect = true,
        MaxAutomaticRedirections = 3,
        ConnectTimeout = TimeSpan.FromSeconds(10),
        ConnectCallback = async (context, ct) =>
        {
            var addresses = await Dns.GetHostAddressesAsync(context.DnsEndPoint.Host, ct);
            var address = addresses.FirstOrDefault(IsPublic) ?? throw new BlockedAddressException();
            if (addresses.Any(a => !IsPublic(a))) throw new BlockedAddressException();

            var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            try
            {
                await socket.ConnectAsync(new IPEndPoint(address, context.DnsEndPoint.Port), ct);
                return new NetworkStream(socket, ownsSocket: true);
            }
            catch
            {
                socket.Dispose();
                throw;
            }
        }
    };

    internal static bool IsPublic(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        if (IPAddress.IsLoopback(address) || address.Equals(IPAddress.Any) || address.Equals(IPAddress.IPv6Any))
            return false;

        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            var b = address.GetAddressBytes();
            return !(b[0] == 10 || b[0] == 127 || b[0] == 0
                || (b[0] == 172 && b[1] is >= 16 and <= 31)
                || (b[0] == 192 && b[1] == 168)
                || (b[0] == 169 && b[1] == 254)          // link-local, cloud metadata
                || (b[0] == 100 && b[1] is >= 64 and <= 127) // carrier-grade NAT
                || b[0] >= 224);                          // multicast and reserved
        }

        return !(address.IsIPv6LinkLocal || address.IsIPv6SiteLocal || address.IsIPv6Multicast
            || (address.GetAddressBytes()[0] & 0xfe) == 0xfc); // unique local (fc00::/7), e.g. Fly's private network
    }

    private sealed class BlockedAddressException : Exception;
}
