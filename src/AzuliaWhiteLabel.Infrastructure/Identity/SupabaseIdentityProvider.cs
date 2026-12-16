using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AzuliaWhiteLabel.Application.Common.Interfaces;
using AzuliaWhiteLabel.Domain.Common;

namespace AzuliaWhiteLabel.Infrastructure.Identity;

/// <summary>
/// Supabase Auth through its admin API, with the service key (server only, never sent to a browser).
/// Base address: <c>{Supabase URL}/auth/v1/</c>.
/// </summary>
internal sealed class SupabaseIdentityProvider(HttpClient http) : IIdentityProvider
{
    public async Task<Result<Guid>> CreateUserAsync(EmailAddress email, string password, CancellationToken ct)
    {
        using var response = await http.PostAsJsonAsync("admin/users",
            new { email = email.Value, password, email_confirm = true }, ct);

        if (response.IsSuccessStatusCode)
            return Result.Success(await ReadIdAsync(response, ct));

        var body = await response.Content.ReadAsStringAsync(ct);
        if (response.StatusCode == HttpStatusCode.UnprocessableEntity && body.Contains("email_exists", StringComparison.Ordinal))
            return Result.Failure<Guid>(IdentityErrors.EmailTaken);

        throw new HttpRequestException($"Supabase Auth refused the account creation ({(int)response.StatusCode}).");
    }

    public async Task<Guid?> VerifyPasswordAsync(EmailAddress email, string password, CancellationToken ct)
    {
        using var response = await http.PostAsJsonAsync("token?grant_type=password",
            new { email = email.Value, password }, ct);
        if (!response.IsSuccessStatusCode) return null;

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        return Guid.Parse(document.RootElement.GetProperty("user").GetProperty("id").GetString()!);
    }

    public async Task SetPasswordAsync(Guid userId, string password, CancellationToken ct)
    {
        using var response = await http.PutAsJsonAsync($"admin/users/{userId}", new { password }, ct);
        response.EnsureSuccessStatusCode();
    }

    public async Task DeleteUserAsync(Guid userId, CancellationToken ct)
    {
        using var response = await http.DeleteAsync($"admin/users/{userId}", ct);
        if (response.StatusCode != HttpStatusCode.NotFound) response.EnsureSuccessStatusCode();
    }

    private static async Task<Guid> ReadIdAsync(HttpResponseMessage response, CancellationToken ct)
    {
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        var root = document.RootElement.TryGetProperty("user", out var user) ? user : document.RootElement;
        return Guid.Parse(root.GetProperty("id").GetString()!);
    }
}

/// <summary>Development without the service key: invitations and password resets answer "unavailable".</summary>
internal sealed class UnconfiguredIdentityProvider : IIdentityProvider
{
    public Task<Result<Guid>> CreateUserAsync(EmailAddress email, string password, CancellationToken ct)
        => Task.FromResult(Result.Failure<Guid>(IdentityErrors.Unavailable));

    public Task<Guid?> VerifyPasswordAsync(EmailAddress email, string password, CancellationToken ct)
        => Task.FromResult<Guid?>(null);

    public Task SetPasswordAsync(Guid userId, string password, CancellationToken ct)
        => throw new InvalidOperationException("Auth:ServiceKey is not configured.");

    public Task DeleteUserAsync(Guid userId, CancellationToken ct) => Task.CompletedTask;
}
