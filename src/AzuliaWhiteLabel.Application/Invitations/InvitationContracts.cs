using AzuliaWhiteLabel.Domain.Common;
using AzuliaWhiteLabel.Domain.Invitations;

namespace AzuliaWhiteLabel.Application.Invitations;

/// <summary>Write side of <see cref="Invitation"/> in the request tenant.</summary>
public interface IInvitationRepository
{
    Task<Invitation?> GetAsync(Guid id, CancellationToken ct);
    Task<Invitation?> GetPendingByEmailAsync(EmailAddress email, CancellationToken ct);
    Task AddAsync(Invitation invitation, CancellationToken ct);
    Task UpdateAsync(Invitation invitation, CancellationToken ct);
}

/// <summary>Write side of <see cref="PasswordResetCode"/> in the request tenant.</summary>
public interface IPasswordResetRepository
{
    /// <summary>Unused, unexpired codes of the user, newest first.</summary>
    Task<IReadOnlyList<PasswordResetCode>> GetOpenAsync(Guid userId, DateTimeOffset now, CancellationToken ct);
    Task AddAsync(PasswordResetCode code, CancellationToken ct);
    Task UpdateAsync(PasswordResetCode code, CancellationToken ct);
}

public interface IInvitationQueries
{
    /// <summary>Pending invitations that include at least one of <paramref name="schoolIds"/>.</summary>
    Task<IReadOnlyList<InvitationDto>> ListPendingAsync(IReadOnlyCollection<Guid> schoolIds, CancellationToken ct);

    /// <summary>Names of the schools of the request tenant, by id.</summary>
    Task<IReadOnlyList<string>> SchoolNamesAsync(IReadOnlyCollection<Guid> schoolIds, CancellationToken ct);
}

/// <param name="Role">camelCase school role.</param>
public sealed record InvitationDto(
    Guid Id, string Email, string FullName, string Role, IReadOnlyList<Guid> SchoolIds, IReadOnlyList<string> SchoolNames,
    DateTimeOffset ExpiresAt, bool Expired);

/// <param name="Code">Shown once: only its hash is stored.</param>
public sealed record InvitationCodeDto(Guid Id, string Code, DateTimeOffset ExpiresAt);

/// <param name="HasAccount">The e-mail already has an account (member of another client): its password is used.</param>
public sealed record InvitationPreviewDto(string FullName, string Role, IReadOnlyList<string> Schools, bool HasAccount);

public sealed record PasswordResetCodeDto(string Code, DateTimeOffset ExpiresAt);
