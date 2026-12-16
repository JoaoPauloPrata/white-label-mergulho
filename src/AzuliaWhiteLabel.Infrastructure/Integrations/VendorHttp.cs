using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using AzuliaWhiteLabel.Domain.Common;
using AzuliaWhiteLabel.Domain.Integrations;
using Microsoft.Extensions.Logging;

namespace AzuliaWhiteLabel.Infrastructure.Integrations;

/// <summary>A vendor response: the JSON or the error, and the HTTP status when there was one.</summary>
internal sealed record VendorResponse(Result<JsonElement> Result, HttpStatusCode? Status);

/// <summary>
/// Plumbing shared by the vendor clients (tasks 122–125). One instance per run, so <see cref="Requests"/> counts the
/// requests of that run.
/// <list type="bullet">
///   <item>A 429 waits for <c>Retry-After</c> (capped) or <see cref="RetryWait"/> and tries again, three times.</item>
///   <item>Errors are <see cref="IntegrationErrors"/>; the response body never reaches a message or a log, because it
///   may echo personal data or the credential itself. Logs carry the path without the query string and the status.</item>
///   <item><see cref="MaxRequests"/> is a budget per run: a loop gone wrong fails instead of draining a paid quota.</item>
/// </list>
/// </summary>
internal sealed class VendorHttp(HttpClient http, string vendor, ILogger logger, TimeProvider clock)
{
    public const int RetriesOn429 = 3;
    private static readonly TimeSpan MaxRetryAfter = TimeSpan.FromMinutes(2);

    public int Requests { get; private set; }

    public TimeSpan RetryWait { get; init; } = TimeSpan.FromSeconds(30);

    public int MaxRequests { get; init; } = 100_000;

    /// <summary>Called before each request with its path (rate limiter of Tecnofit).</summary>
    public Func<string, CancellationToken, Task>? BeforeEach { get; init; }

    public async Task<VendorResponse> SendAsync(Func<HttpRequestMessage> request, CancellationToken ct)
    {
        for (var attempt = 0; ; attempt++)
        {
            if (Requests >= MaxRequests) return new VendorResponse(Result.Failure<JsonElement>(IntegrationErrors.VendorTooLarge), null);

            using var message = request();
            var label = Label(message.RequestUri!);
            if (BeforeEach is not null) await BeforeEach(label, ct);
            Requests++;

            var (result, status, wait) = await CallAsync(message, label, ct);
            if (status == HttpStatusCode.TooManyRequests && attempt < RetriesOn429)
            {
                logger.LogWarning("{Vendor} {Path}: HTTP 429, retrying", vendor, label);
                await Task.Delay(wait ?? RetryWait, clock, ct);
                continue;
            }
            return new VendorResponse(result, status);
        }
    }

    public async Task<Result<JsonElement>> GetAsync(Uri uri, Action<HttpRequestMessage> authorize, CancellationToken ct)
        => (await SendAsync(() =>
        {
            var message = new HttpRequestMessage(HttpMethod.Get, uri);
            message.Headers.Accept.ParseAdd("application/json");
            authorize(message);
            return message;
        }, ct)).Result;

    private async Task<(Result<JsonElement>, HttpStatusCode?, TimeSpan?)> CallAsync(
        HttpRequestMessage message, string label, CancellationToken ct)
    {
        try
        {
            using var response = await http.SendAsync(message, ct);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("{Vendor} {Path} answered HTTP {Status}", vendor, label, (int)response.StatusCode);
                var retryAfter = response.Headers.RetryAfter?.Delta
                    ?? (response.Headers.RetryAfter?.Date is { } when ? when - clock.GetUtcNow() : null);
                TimeSpan? wait = retryAfter is { } r && r > TimeSpan.Zero ? (r > MaxRetryAfter ? MaxRetryAfter : r) : null;
                return (Result.Failure<JsonElement>(ErrorFor(response.StatusCode)), response.StatusCode, wait);
            }

            var text = await response.Content.ReadAsStringAsync(ct);
            if (string.IsNullOrWhiteSpace(text)) return (Result.Success(default(JsonElement)), response.StatusCode, null);
            using var document = JsonDocument.Parse(text);
            return (Result.Success(document.RootElement.Clone()), response.StatusCode, null);
        }
        catch (JsonException)
        {
            logger.LogWarning("{Vendor} {Path}: unreadable JSON", vendor, label);
            return (Result.Failure<JsonElement>(IntegrationErrors.VendorBadResponse), null, null);
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning("{Vendor} {Path}: timeout", vendor, label);
            return (Result.Failure<JsonElement>(IntegrationErrors.VendorUnavailable), null, null);
        }
        catch (HttpRequestException ex)
        {
            logger.LogWarning("{Vendor} {Path}: network failure ({Error})", vendor, label, ex.HttpRequestError);
            return (Result.Failure<JsonElement>(IntegrationErrors.VendorUnavailable), null, null);
        }
    }

    public static Error ErrorFor(HttpStatusCode status) => status switch
    {
        HttpStatusCode.Unauthorized => IntegrationErrors.VendorRejected,
        HttpStatusCode.Forbidden => IntegrationErrors.VendorForbidden,
        HttpStatusCode.TooManyRequests => IntegrationErrors.VendorRateLimited,
        HttpStatusCode.NotFound => IntegrationErrors.VendorNotFound,
        _ when (int)status >= 500 => IntegrationErrors.VendorUnavailable,
        _ => IntegrationErrors.VendorRequestRejected
    };

    /// <summary>Only the path: the query string may carry a name or a document number.</summary>
    public static string Label(Uri uri) => uri.IsAbsoluteUri ? uri.AbsolutePath : uri.OriginalString.Split('?')[0];

    public static JsonSerializerOptions Json { get; } = new(JsonSerializerDefaults.Web)
    {
        NumberHandling = JsonNumberHandling.AllowReadingFromString
    };

    /// <summary>The items of a JSON page, as <typeparamref name="T"/>; a malformed item fails the whole page.</summary>
    public static Result<List<T>> Items<T>(JsonElement array)
    {
        if (array.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined) return Result.Success(new List<T>());
        if (array.ValueKind != JsonValueKind.Array) return Result.Failure<List<T>>(IntegrationErrors.VendorBadResponse);
        try
        {
            return Result.Success(array.EnumerateArray().Select(e => e.Deserialize<T>(Json)).OfType<T>().ToList());
        }
        catch (JsonException)
        {
            return Result.Failure<List<T>>(IntegrationErrors.VendorBadResponse);
        }
    }
}

/// <summary>Reading the vendors' texts: vocabulary is compared normalized, dates are wall dates.</summary>
internal static partial class VendorText
{
    /// <summary>Lowercase, no accents, trimmed: localized vocabulary ("Férias", "ferias") compares equal.</summary>
    public static string Normalize(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "";
        var decomposed = raw.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) builder.Append(c);
        return builder.ToString().Normalize(NormalizationForm.FormC);
    }

    /// <summary>
    /// The date as written: <c>yyyy-MM-dd[THH:mm...][zone]</c> or <c>dd/MM/yyyy[ HH:mm]</c>. The zone suffix is ignored
    /// on purpose (Azulia trap 3): a birth date "2018-05-10T23:30:00-03:00" is day 10, never 11. Epoch milliseconds
    /// (Pacto) are read in UTC-3.
    /// </summary>
    public static DateOnly? Date(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var text = raw.Trim();
        var iso = IsoDate().Match(text);
        if (iso.Success) return Build(iso.Groups["y"].Value, iso.Groups["m"].Value, iso.Groups["d"].Value);
        var br = BrDate().Match(text);
        if (br.Success) return Build(br.Groups["y"].Value, br.Groups["m"].Value, br.Groups["d"].Value);
        if (long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var epoch) && epoch > 0)
            return DateOnly.FromDateTime(DateTimeOffset.FromUnixTimeMilliseconds(epoch).ToOffset(TimeSpan.FromHours(-3)).DateTime);
        return null;

        static DateOnly? Build(string y, string m, string d)
        {
            var ci = CultureInfo.InvariantCulture;
            try
            {
                return new DateOnly(int.Parse(y, ci), int.Parse(m, ci), int.Parse(d, ci));
            }
            catch (ArgumentOutOfRangeException)
            {
                return null;
            }
        }
    }

    public static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    public static string Digits(string? text) => string.Concat((text ?? "").Where(char.IsAsciiDigit));

    /// <summary>"male", "female" or null: never a guess.</summary>
    public static string? Gender(string? raw) => Normalize(raw) switch
    {
        "m" or "male" or "masculino" => "male",
        "f" or "female" or "feminino" => "female",
        _ => null
    };

    [GeneratedRegex(@"^(?<y>\d{4})-(?<m>\d{2})-(?<d>\d{2})")]
    private static partial Regex IsoDate();

    [GeneratedRegex(@"^(?<d>\d{2})/(?<m>\d{2})/(?<y>\d{4})")]
    private static partial Regex BrDate();
}

/// <summary>Accepts text or number where the vendor documents text (Tecnofit's <c>modality.name</c>, Next Fit).</summary>
internal sealed class FlexibleTextConverter : JsonConverter<string?>
{
    public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        switch (reader.TokenType)
        {
            case JsonTokenType.String: return reader.GetString();
            case JsonTokenType.Number:
                return reader.TryGetInt64(out var n)
                    ? n.ToString(CultureInfo.InvariantCulture)
                    : reader.GetDouble().ToString(CultureInfo.InvariantCulture);
            case JsonTokenType.True: return "true";
            case JsonTokenType.False: return "false";
            case JsonTokenType.Null: return null;
            default:
                reader.Skip();
                return null;
        }
    }

    public override void Write(Utf8JsonWriter writer, string? value, JsonSerializerOptions options)
    {
        if (value is null) writer.WriteNullValue();
        else writer.WriteStringValue(value);
    }
}
