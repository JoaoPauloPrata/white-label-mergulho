using AzuliaWhiteLabel.Domain.Common;

namespace AzuliaWhiteLabel.Application.Common.Interfaces;

/// <summary>
/// User accounts (Supabase Auth admin API in production). Accounts are project-wide: one e-mail, one account
/// for every tenant. Only the server talks to it, with the service key.
/// </summary>
public interface IIdentityProvider
{
    /// <summary>Creates a confirmed account. Fails with <see cref="IdentityErrors.EmailTaken"/> when it exists.</summary>
    Task<Result<Guid>> CreateUserAsync(EmailAddress email, string password, CancellationToken ct);

    /// <summary>Id of the account when the password is right; null otherwise.</summary>
    Task<Guid?> VerifyPasswordAsync(EmailAddress email, string password, CancellationToken ct);

    Task SetPasswordAsync(Guid userId, string password, CancellationToken ct);

    Task DeleteUserAsync(Guid userId, CancellationToken ct);
}

public static class IdentityErrors
{
    public static readonly Error EmailTaken = Error.Conflict("Identity.EmailTaken");
    public static readonly Error Unavailable = Error.BusinessRule("Identity.Unavailable");
}
