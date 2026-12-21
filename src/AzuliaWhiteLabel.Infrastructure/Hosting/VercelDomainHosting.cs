using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AzuliaWhiteLabel.Application.Platform;
using AzuliaWhiteLabel.Domain.Common;
using AzuliaWhiteLabel.Domain.Tenants;
using Microsoft.Extensions.Logging;

namespace AzuliaWhiteLabel.Infrastructure.Hosting;

/// <summary>Settings of the Vercel project that serves the frontend (section <c>Vercel</c>).</summary>
/// <param name="TeamId">Team that owns the project; empty for a personal account.</param>
internal sealed record VercelOptions(string Token, string ProjectId, string? TeamId);

/// <summary>
/// Custom domains on the Vercel project of the frontend (task 014), through the REST API: add the domain to the
/// project, read the DNS it expects and ask it to verify. Vercel issues the TLS certificate by itself once the DNS is
/// right. Response bodies never reach a log: they may echo the token scope.
/// </summary>
internal sealed class VercelDomainHosting(HttpClient http, VercelOptions options, ILogger<VercelDomainHosting> logger)
    : IDomainHosting
{
    public const string HttpClientName = "Vercel";

    // Used when the configuration endpoint does not recommend a value (documented defaults of Vercel).
    private const string DefaultCname = "cname.vercel-dns.com";
    private const string DefaultIpv4 = "76.76.21.21";

    private string Project => Uri.EscapeDataString(options.ProjectId);

    public async Task<Result> AddAsync(HostName host, CancellationToken ct)
    {
        using var response = await http.PostAsJsonAsync(Url($"v10/projects/{Project}/domains"), new { name = host.Value }, ct);
        if (response.IsSuccessStatusCode) return Result.Success();

        // 409: on this project already (fine: a retry after a failed save) or on another project or account.
        if (response.StatusCode == HttpStatusCode.Conflict)
        {
            var existing = await GetProjectDomainAsync(host, ct);
            if (existing.IsFailure) return Result.Failure(existing.Error);
            return existing.Value is null ? Result.Failure(DomainHostingErrors.InUseElsewhere) : Result.Success();
        }

        return Fail(response, "add", host);
    }

    public async Task<Result<DomainHostingStatus>> CheckAsync(HostName host, CancellationToken ct)
    {
        var found = await GetProjectDomainAsync(host, ct);
        if (found.IsFailure) return Result.Failure<DomainHostingStatus>(found.Error);
        if (found.Value is null)
        {
            // Removed from the project by hand: register it again.
            var added = await AddAsync(host, ct);
            if (added.IsFailure) return Result.Failure<DomainHostingStatus>(added.Error);
            found = await GetProjectDomainAsync(host, ct);
            if (found.IsFailure) return Result.Failure<DomainHostingStatus>(found.Error);
            if (found.Value is null) return Result.Failure<DomainHostingStatus>(DomainHostingErrors.Unavailable);
        }

        var domain = found.Value.Value;
        var verified = domain.GetProperty("verified").GetBoolean();
        if (!verified)
        {
            // Not verified: the TXT challenge is pending. Asking to verify fails until the record exists; the domain
            // read afterwards tells the outcome either way.
            using var _ = await http.PostAsync(Url($"v9/projects/{Project}/domains/{Escape(host)}/verify"), null, ct);
            var again = await GetProjectDomainAsync(host, ct);
            if (again.IsFailure) return Result.Failure<DomainHostingStatus>(again.Error);
            if (again.Value is { } refreshed) domain = refreshed;
            verified = domain.GetProperty("verified").GetBoolean();
        }

        using var response = await http.GetAsync(
            Url($"v6/domains/{Escape(host)}/config", $"projectIdOrName={Project}"), ct);
        if (!response.IsSuccessStatusCode) return Fail<DomainHostingStatus>(response, "config", host);
        var config = await response.Content.ReadFromJsonAsync<JsonElement>(ct);

        var misconfigured = !config.TryGetProperty("misconfigured", out var flag) || flag.GetBoolean();
        var records = new List<DnsRecordDto> { RoutingRecord(host, domain, config) };
        if (domain.TryGetProperty("verification", out var challenges) && challenges.ValueKind == JsonValueKind.Array)
            records.AddRange(challenges.EnumerateArray().Select(c => new DnsRecordDto(
                c.GetProperty("type").GetString()!, c.GetProperty("domain").GetString()!, c.GetProperty("value").GetString()!,
                "ownership")));

        return Result.Success(new DomainHostingStatus(verified && !misconfigured, records));
    }

    public async Task<Result> RemoveAsync(HostName host, CancellationToken ct)
    {
        using var response = await http.DeleteAsync(Url($"v9/projects/{Project}/domains/{Escape(host)}"), ct);
        return response.IsSuccessStatusCode || response.StatusCode == HttpStatusCode.NotFound
            ? Result.Success()
            : Fail(response, "remove", host);
    }

    // null: the project does not have the domain.
    private async Task<Result<JsonElement?>> GetProjectDomainAsync(HostName host, CancellationToken ct)
    {
        using var response = await http.GetAsync(Url($"v9/projects/{Project}/domains/{Escape(host)}"), ct);
        if (response.StatusCode == HttpStatusCode.NotFound) return Result.Success<JsonElement?>(null);
        if (!response.IsSuccessStatusCode) return Fail<JsonElement?>(response, "get", host);
        return Result.Success<JsonElement?>(await response.Content.ReadFromJsonAsync<JsonElement>(ct));
    }

    // Apex domains (escola.com.br) need an A record; subdomains (app.escola.com.br) a CNAME.
    private static DnsRecordDto RoutingRecord(HostName host, JsonElement domain, JsonElement config)
    {
        var apex = domain.TryGetProperty("apexName", out var apexName) && apexName.GetString() == host.Value;
        return apex
            ? new DnsRecordDto("A", host.Value, Preferred(config, "recommendedIPv4", v => v.EnumerateArray().First().GetString()!)
                ?? DefaultIpv4, "routing")
            : new DnsRecordDto("CNAME", host.Value, Preferred(config, "recommendedCNAME", v => v.GetString()!.TrimEnd('.'))
                ?? DefaultCname, "routing");
    }

    // rank 1 is the value Vercel prefers.
    private static string? Preferred(JsonElement config, string property, Func<JsonElement, string> read)
    {
        if (!config.TryGetProperty(property, out var list) || list.ValueKind != JsonValueKind.Array) return null;
        var best = list.EnumerateArray()
            .Where(e => e.TryGetProperty("rank", out var rank) && rank.GetInt32() == 1 && e.TryGetProperty("value", out _))
            .Select(e => e.GetProperty("value"))
            .FirstOrDefault();
        if (best.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null) return null;
        if (best.ValueKind == JsonValueKind.Array && best.GetArrayLength() == 0) return null;
        return read(best);
    }

    private Result Fail(HttpResponseMessage response, string operation, HostName host)
        => Result.Failure(ErrorFor(response, operation, host));

    private Result<T> Fail<T>(HttpResponseMessage response, string operation, HostName host)
        => Result.Failure<T>(ErrorFor(response, operation, host));

    private Error ErrorFor(HttpResponseMessage response, string operation, HostName host)
    {
        logger.LogWarning("Vercel {Operation} for {Host}: HTTP {Status}", operation, host.Value, (int)response.StatusCode);
        // 400: a domain Vercel does not accept (invalid name, reserved suffix such as *.vercel.app).
        return response.StatusCode == HttpStatusCode.BadRequest ? DomainHostingErrors.Rejected : DomainHostingErrors.Unavailable;
    }

    private string Url(string path, string? query = null)
    {
        var parameters = new[] { query, string.IsNullOrWhiteSpace(options.TeamId) ? null : $"teamId={Uri.EscapeDataString(options.TeamId)}" }
            .Where(p => p is not null);
        var joined = string.Join('&', parameters);
        return joined.Length == 0 ? path : $"{path}?{joined}";
    }

    private static string Escape(HostName host) => Uri.EscapeDataString(host.Value);
}

/// <summary>Without <c>Vercel:Token</c> and <c>Vercel:ProjectId</c> (development): custom domains are refused.</summary>
internal sealed class UnconfiguredDomainHosting : IDomainHosting
{
    public Task<Result> AddAsync(HostName host, CancellationToken ct) => Task.FromResult(Result.Failure(DomainHostingErrors.Unavailable));

    public Task<Result<DomainHostingStatus>> CheckAsync(HostName host, CancellationToken ct)
        => Task.FromResult(Result.Failure<DomainHostingStatus>(DomainHostingErrors.Unavailable));

    public Task<Result> RemoveAsync(HostName host, CancellationToken ct) => Task.FromResult(Result.Failure(DomainHostingErrors.Unavailable));
}
