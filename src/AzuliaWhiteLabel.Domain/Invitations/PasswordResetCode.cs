using AzuliaWhiteLabel.Domain.Common;

namespace AzuliaWhiteLabel.Domain.Invitations;

public static class PasswordResetErrors
{
    /// <summary>Wrong e-mail/code, expired or used: one answer for all.</summary>
    public static readonly Error InvalidCode = Error.Validation("PasswordReset.InvalidCode");
    public static readonly Error CannotResetAdmin = Error.Forbidden("PasswordReset.CannotResetAdmin");
    public static readonly Error CurrentPasswordWrong = Error.Validation("PasswordReset.CurrentPasswordWrong");
}

/// <summary>
/// Code a manager hands to a member who forgot the password (task 023; there is no transactional e-mail).
/// Valid for 24 hours, used once. With it the member sets a new password directly: no temporary password.
/// </summary>
public sealed class PasswordResetCode : Entity
{
    public static readonly TimeSpan Validity = TimeSpan.FromHours(24);

    private PasswordResetCode() { }

    public Guid TenantId { get; private set; }
    public Guid UserId { get; private set; }
    public string CodeHash { get; private set; } = null!;
    public DateTimeOffset ExpiresAt { get; private set; }
    public DateTimeOffset? UsedAt { get; private set; }
    public Guid CreatedBy { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public static (PasswordResetCode Code, string Plain) Issue(Guid tenantId, Guid userId, Guid createdBy, DateTimeOffset now)
    {
        var (plain, hash) = SecretCode.Generate();
        return (new PasswordResetCode
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenantId,
            UserId = userId,
            CodeHash = hash,
            ExpiresAt = now + Validity,
            CreatedBy = createdBy,
            CreatedAt = now
        }, plain);
    }

    // Persistence only.
    public static PasswordResetCode Restore(Guid id, Guid tenantId, Guid userId, string codeHash, DateTimeOffset expiresAt,
        DateTimeOffset? usedAt, Guid createdBy, DateTimeOffset createdAt) => new()
    {
        Id = id, TenantId = tenantId, UserId = userId, CodeHash = codeHash, ExpiresAt = expiresAt, UsedAt = usedAt,
        CreatedBy = createdBy, CreatedAt = createdAt
    };

    public Result Use(string code, DateTimeOffset now)
    {
        if (UsedAt is not null || now >= ExpiresAt || !SecretCode.Matches(code, CodeHash))
            return Result.Failure(PasswordResetErrors.InvalidCode);

        UsedAt = now;
        return Result.Success();
    }
}
