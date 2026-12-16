using AzuliaWhiteLabel.Domain.Access;
using AzuliaWhiteLabel.Domain.Common;

namespace AzuliaWhiteLabel.Domain.Invitations;

public enum InvitationStatus
{
    Pending,
    Completed,
    Cancelled
}

public static class InvitationErrors
{
    public static readonly Error NotFound = Error.NotFound("Invitation.NotFound");
    public static readonly Error NameInvalid = Error.Validation("Invitation.NameInvalid");
    public static readonly Error SchoolsRequired = Error.Validation("Invitation.SchoolsRequired");
    public static readonly Error AlreadyPending = Error.Conflict("Invitation.AlreadyPending");
    public static readonly Error AlreadyMember = Error.Conflict("Invitation.AlreadyMember");
    public static readonly Error NotPending = Error.BusinessRule("Invitation.NotPending");

    /// <summary>Wrong e-mail/code pair, expired, used or cancelled: one answer for all, so nothing leaks.</summary>
    public static readonly Error InvalidCode = Error.Validation("Invitation.InvalidCode");

    /// <summary>The e-mail already has an account and the password does not match it.</summary>
    public static readonly Error ExistingAccountPasswordMismatch = Error.Validation("Invitation.ExistingAccountPasswordMismatch");
}

/// <summary>
/// Pre-registration of a staff member (task 022): the manager fills name, e-mail, role and schools; the person
/// completes the registration with the code, which is valid for 14 days and used once.
/// </summary>
public sealed class Invitation : Entity
{
    public static readonly TimeSpan Validity = TimeSpan.FromDays(14);

    private readonly List<Guid> _schoolIds = [];

    private Invitation() { }

    public Guid TenantId { get; private set; }
    public EmailAddress Email { get; private set; } = null!;
    public string FullName { get; private set; } = null!;
    public SchoolRole Role { get; private set; }
    public string CodeHash { get; private set; } = null!;
    public InvitationStatus Status { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }
    public Guid InvitedBy { get; private set; }
    public Guid? CompletedUserId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public IReadOnlyList<Guid> SchoolIds => _schoolIds.AsReadOnly();

    /// <summary>Returns the invitation and the plain code, shown once to who invited.</summary>
    public static Result<(Invitation Invitation, string Code)> Create(Guid tenantId, EmailAddress email, string fullName,
        SchoolRole role, IReadOnlyCollection<Guid> schoolIds, Guid invitedBy, DateTimeOffset now)
    {
        var name = NormalizeName(fullName);
        if (name is null)
            return Result.Failure<(Invitation, string)>(InvitationErrors.NameInvalid);
        if (schoolIds.Count == 0)
            return Result.Failure<(Invitation, string)>(InvitationErrors.SchoolsRequired);

        var (plain, hash) = SecretCode.Generate();
        var invitation = new Invitation
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenantId,
            Email = email,
            FullName = name,
            Role = role,
            CodeHash = hash,
            Status = InvitationStatus.Pending,
            ExpiresAt = now + Validity,
            InvitedBy = invitedBy,
            CreatedAt = now,
            UpdatedAt = now
        };
        invitation._schoolIds.AddRange(schoolIds.Distinct());
        return Result.Success((invitation, plain));
    }

    // Persistence only: rebuilds the aggregate from stored state without re-running invariants.
    public static Invitation Restore(Guid id, Guid tenantId, EmailAddress email, string fullName, SchoolRole role,
        string codeHash, InvitationStatus status, DateTimeOffset expiresAt, Guid invitedBy, Guid? completedUserId,
        DateTimeOffset createdAt, DateTimeOffset updatedAt, IEnumerable<Guid> schoolIds)
    {
        var invitation = new Invitation
        {
            Id = id, TenantId = tenantId, Email = email, FullName = fullName, Role = role, CodeHash = codeHash,
            Status = status, ExpiresAt = expiresAt, InvitedBy = invitedBy, CompletedUserId = completedUserId,
            CreatedAt = createdAt, UpdatedAt = updatedAt
        };
        invitation._schoolIds.AddRange(schoolIds);
        return invitation;
    }

    /// <summary>Pending, not expired and the code matches.</summary>
    public bool Accepts(string code, DateTimeOffset now)
        => Status == InvitationStatus.Pending && now < ExpiresAt && SecretCode.Matches(code, CodeHash);

    public Result Update(string fullName, SchoolRole role, IReadOnlyCollection<Guid> schoolIds, DateTimeOffset now)
    {
        if (Status != InvitationStatus.Pending) return Result.Failure(InvitationErrors.NotPending);
        var name = NormalizeName(fullName);
        if (name is null) return Result.Failure(InvitationErrors.NameInvalid);
        if (schoolIds.Count == 0) return Result.Failure(InvitationErrors.SchoolsRequired);

        FullName = name;
        Role = role;
        _schoolIds.Clear();
        _schoolIds.AddRange(schoolIds.Distinct());
        UpdatedAt = now;
        return Result.Success();
    }

    /// <summary>New code and a new 14-day validity. The old code stops working.</summary>
    public Result<string> ReissueCode(DateTimeOffset now)
    {
        if (Status != InvitationStatus.Pending) return Result.Failure<string>(InvitationErrors.NotPending);

        var (plain, hash) = SecretCode.Generate();
        CodeHash = hash;
        ExpiresAt = now + Validity;
        UpdatedAt = now;
        return Result.Success(plain);
    }

    public Result Cancel(DateTimeOffset now)
    {
        if (Status != InvitationStatus.Pending) return Result.Failure(InvitationErrors.NotPending);
        Status = InvitationStatus.Cancelled;
        UpdatedAt = now;
        return Result.Success();
    }

    public Result Complete(Guid userId, DateTimeOffset now)
    {
        if (Status != InvitationStatus.Pending || now >= ExpiresAt) return Result.Failure(InvitationErrors.InvalidCode);
        Status = InvitationStatus.Completed;
        CompletedUserId = userId;
        UpdatedAt = now;
        return Result.Success();
    }

    private static string? NormalizeName(string? fullName)
    {
        var name = string.Join(' ', (fullName ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return name.Length is 0 or > 200 ? null : name;
    }
}
