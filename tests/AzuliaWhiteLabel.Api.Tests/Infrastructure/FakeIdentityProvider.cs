using System.Collections.Concurrent;
using AzuliaWhiteLabel.Application.Common.Interfaces;
using AzuliaWhiteLabel.Domain.Common;

namespace AzuliaWhiteLabel.Api.Tests.Infrastructure;

/// <summary>In-memory accounts in place of the Supabase Auth admin API.</summary>
public sealed class FakeIdentityProvider : IIdentityProvider
{
    private readonly ConcurrentDictionary<string, (Guid Id, string Password)> _accounts = new();

    public Task<Result<Guid>> CreateUserAsync(EmailAddress email, string password, CancellationToken ct)
    {
        var id = Guid.NewGuid();
        return Task.FromResult(_accounts.TryAdd(email.Value, (id, password))
            ? Result.Success(id)
            : Result.Failure<Guid>(IdentityErrors.EmailTaken));
    }

    public Task<Guid?> VerifyPasswordAsync(EmailAddress email, string password, CancellationToken ct)
        => Task.FromResult(_accounts.TryGetValue(email.Value, out var account) && account.Password == password
            ? account.Id
            : (Guid?)null);

    public Task SetPasswordAsync(Guid userId, string password, CancellationToken ct)
    {
        var entry = _accounts.Single(a => a.Value.Id == userId);
        _accounts[entry.Key] = (userId, password);
        return Task.CompletedTask;
    }

    public Task DeleteUserAsync(Guid userId, CancellationToken ct)
    {
        foreach (var entry in _accounts.Where(a => a.Value.Id == userId).ToList())
            _accounts.TryRemove(entry.Key, out _);
        return Task.CompletedTask;
    }

    /// <summary>An account that already exists (e.g. member of another client).</summary>
    public Guid AddAccount(string email, string password)
    {
        var id = Guid.NewGuid();
        _accounts[email] = (id, password);
        return id;
    }

    public string? PasswordOf(string email) => _accounts.TryGetValue(email, out var a) ? a.Password : null;

    public Guid? IdOf(string email) => _accounts.TryGetValue(email, out var a) ? a.Id : null;
}
