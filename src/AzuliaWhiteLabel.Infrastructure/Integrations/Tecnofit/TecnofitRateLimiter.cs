using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace AzuliaWhiteLabel.Infrastructure.Integrations.Tecnofit;

/// <summary>
/// Keeps the requests to Tecnofit below its documented limit, which is <b>per IP</b>: 100 a minute per endpoint and
/// 200 a minute on the whole API. Per IP means every school of this API shares it (the Fly machine leaves through one
/// address), so this is a singleton. It keeps a margin (90 and 180) because Tecnofit's clock and ours are not aligned:
/// our sliding minute may fall across two of theirs. A 429 that still gets through is retried by <see cref="VendorHttp"/>.
/// "Endpoint" is the path without ids: <c>/v1/customers/12/contracts</c> and <c>/v1/customers/13/contracts</c> count
/// together, the most conservative reading of the documentation.
/// </summary>
internal sealed partial class TecnofitRateLimiter(TimeProvider clock, int perEndpoint = 90, int global = 180, TimeSpan? window = null)
{
    private readonly TimeSpan _window = window ?? TimeSpan.FromMinutes(1);

    private readonly Lock _lock = new();
    private readonly Queue<DateTimeOffset> _global = new();
    private readonly Dictionary<string, Queue<DateTimeOffset>> _byEndpoint = new(StringComparer.Ordinal);

    /// <summary>Waits until the request fits both limits, then records it.</summary>
    public async Task WaitAsync(string path, CancellationToken ct)
    {
        var key = Template(path);
        while (true)
        {
            TimeSpan wait;
            lock (_lock)
            {
                var now = clock.GetUtcNow();
                if (!_byEndpoint.TryGetValue(key, out var endpoint)) _byEndpoint[key] = endpoint = new Queue<DateTimeOffset>();
                Expire(_global, now);
                Expire(endpoint, now);
                if (_global.Count < global && endpoint.Count < perEndpoint)
                {
                    _global.Enqueue(now);
                    endpoint.Enqueue(now);
                    return;
                }
                var globalFree = _global.Count >= global ? _global.Peek() + _window - now : TimeSpan.Zero;
                var endpointFree = endpoint.Count >= perEndpoint ? endpoint.Peek() + _window - now : TimeSpan.Zero;
                wait = globalFree > endpointFree ? globalFree : endpointFree;
            }
            await Task.Delay(wait > TimeSpan.Zero ? wait : TimeSpan.FromMilliseconds(10), clock, ct);
        }
    }

    private void Expire(Queue<DateTimeOffset> queue, DateTimeOffset now)
    {
        while (queue.Count > 0 && now - queue.Peek() >= _window) queue.Dequeue();
    }

    /// <summary><c>/v1/customers/12/contracts</c> → <c>/v1/customers/{id}/contracts</c>.</summary>
    internal static string Template(string path) => "/" + IdSegment().Replace(path.Split('?')[0].Trim('/'), "{id}");

    [GeneratedRegex(@"(?<=^|/)\d+(?=/|$)")]
    private static partial Regex IdSegment();
}

/// <summary>
/// Access tokens of Tecnofit kept between runs (login also counts in the limit). Keyed by a hash of the key pair, so a
/// new credential never reuses the old token and the dictionary never holds the secret itself.
/// </summary>
internal sealed class TecnofitTokenCache
{
    private readonly ConcurrentDictionary<string, (string Token, DateTimeOffset ExpiresAt)> _tokens = new();

    public string? Get(string apiKey, string apiSecret, long? companyId, DateTimeOffset now)
        => _tokens.TryGetValue(Key(apiKey, apiSecret, companyId), out var entry) && entry.ExpiresAt > now ? entry.Token : null;

    public void Set(string apiKey, string apiSecret, long? companyId, string token, DateTimeOffset expiresAt)
        => _tokens[Key(apiKey, apiSecret, companyId)] = (token, expiresAt);

    public void Forget(string apiKey, string apiSecret, long? companyId) => _tokens.TryRemove(Key(apiKey, apiSecret, companyId), out _);

    private static string Key(string apiKey, string apiSecret, long? companyId)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{apiKey}\n{apiSecret}\n{companyId}")));
}
