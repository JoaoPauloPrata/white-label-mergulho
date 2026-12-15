using AzuliaWhiteLabel.Domain.Common;

namespace AzuliaWhiteLabel.Domain.Profiles;

/// <summary>
/// Personal data of a user account. One per Supabase Auth user, shared by every tenant the person belongs to.
/// CPF, phone and birth date are personal data: only the user and management roles read them.
/// </summary>
public sealed class Profile
{
    private const int MaxNameLength = 200;

    private Profile() { }

    public Guid UserId { get; private set; }
    public string FullName { get; private set; } = null!;

    /// <summary>E-mail of the account (set when an invitation is completed).</summary>
    public EmailAddress? Email { get; private set; }
    public Cpf? Cpf { get; private set; }
    public PhoneNumber? Phone { get; private set; }
    public DateOnly? BirthDate { get; private set; }

    /// <summary>Set by invitation or reset; the API refuses everything but the password change until cleared.</summary>
    public bool MustChangePassword { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>Profile data a user must fill before using the platform (task 024).</summary>
    public bool IsComplete => Cpf is not null && Phone is not null && BirthDate is not null;

    public static Result<Profile> Create(Guid userId, string fullName, DateTimeOffset now)
    {
        var name = NormalizeName(fullName);
        if (name is null)
            return Result.Failure<Profile>(ProfileErrors.NameInvalid);

        return Result.Success(new Profile
        {
            UserId = userId,
            FullName = name,
            CreatedAt = now,
            UpdatedAt = now
        });
    }

    // Persistence only: rebuilds the entity from stored state without re-running invariants.
    public static Profile Restore(Guid userId, string fullName, EmailAddress? email, Cpf? cpf, PhoneNumber? phone, DateOnly? birthDate,
        bool mustChangePassword, DateTimeOffset createdAt, DateTimeOffset updatedAt) => new()
    {
        UserId = userId,
        FullName = fullName,
        Email = email,
        Cpf = cpf,
        Phone = phone,
        BirthDate = birthDate,
        MustChangePassword = mustChangePassword,
        CreatedAt = createdAt,
        UpdatedAt = updatedAt
    };

    public Result UpdatePersonalData(string fullName, Cpf? cpf, PhoneNumber? phone, DateOnly? birthDate,
        DateTimeOffset now)
    {
        var name = NormalizeName(fullName);
        if (name is null)
            return Result.Failure(ProfileErrors.NameInvalid);

        if (birthDate is { } date && !IsPlausibleBirthDate(date, now))
            return Result.Failure(ProfileErrors.BirthDateInvalid);

        FullName = name;
        Cpf = cpf;
        Phone = phone;
        BirthDate = birthDate;
        UpdatedAt = now;
        return Result.Success();
    }

    public void SetEmail(EmailAddress email, DateTimeOffset now)
    {
        Email = email;
        UpdatedAt = now;
    }

    public void RequirePasswordChange(DateTimeOffset now)
    {
        MustChangePassword = true;
        UpdatedAt = now;
    }

    public void PasswordChanged(DateTimeOffset now)
    {
        MustChangePassword = false;
        UpdatedAt = now;
    }

    public static bool IsPlausibleBirthDate(DateOnly date, DateTimeOffset now)
    {
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        return date <= today && date >= today.AddYears(-120);
    }

    private static string? NormalizeName(string? fullName)
    {
        var name = string.Join(' ', (fullName ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return name.Length is 0 or > MaxNameLength ? null : name;
    }
}
