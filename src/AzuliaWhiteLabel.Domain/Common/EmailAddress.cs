using System.Net.Mail;

namespace AzuliaWhiteLabel.Domain.Common;

/// <summary>An e-mail address in lowercase.</summary>
public sealed record EmailAddress
{
    public static readonly Error Invalid = Error.Validation("Email.Invalid");

    private EmailAddress(string value) => Value = value;

    public string Value { get; }

    public static Result<EmailAddress> Create(string? raw)
    {
        var value = raw?.Trim().ToLowerInvariant() ?? string.Empty;
        if (value.Length is < 3 or > 320 || !MailAddress.TryCreate(value, out var parsed) || parsed.Address != value
            || !parsed.Host.Contains('.'))
            return Result.Failure<EmailAddress>(Invalid);

        return Result.Success(new EmailAddress(value));
    }

    // Persistence only: the value was validated when it was stored.
    public static EmailAddress Restore(string value) => new(value);

    public override string ToString() => Value;
}

/// <summary>Password rules checked before calling the identity provider.</summary>
public static class PasswordPolicy
{
    public static readonly Error TooWeak = Error.Validation("Password.TooWeak");

    // 72 bytes is the bcrypt limit of Supabase Auth.
    public static Result Check(string? password)
        => password is { Length: >= 8 } && System.Text.Encoding.UTF8.GetByteCount(password) <= 72
           && password.Distinct().Count() > 2
            ? Result.Success()
            : Result.Failure(TooWeak);
}
