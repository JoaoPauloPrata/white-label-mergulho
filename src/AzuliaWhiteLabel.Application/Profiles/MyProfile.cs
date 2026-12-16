using AzuliaWhiteLabel.Application.Common.Interfaces;
using AzuliaWhiteLabel.Domain.Common;
using AzuliaWhiteLabel.Domain.Profiles;
using Mediator;

namespace AzuliaWhiteLabel.Application.Profiles;

/// <summary>Own profile with the personal data (only the user reads it here; task 024).</summary>
public sealed record GetMyProfileQuery : IQuery<Result<MyProfileDto>>;

public sealed record UpdateMyProfileCommand(string FullName, string? Cpf, string? Phone, DateOnly? BirthDate)
    : ICommand<Result>;

public sealed record MyProfileDto(
    string FullName, string? Email, string? Cpf, string? Phone, DateOnly? BirthDate, bool IsComplete,
    bool MustChangePassword);

internal sealed class GetMyProfileHandler(IProfileRepository profiles, ICurrentUser currentUser)
    : IQueryHandler<GetMyProfileQuery, Result<MyProfileDto>>
{
    public async ValueTask<Result<MyProfileDto>> Handle(GetMyProfileQuery query, CancellationToken ct)
    {
        var profile = await profiles.GetAsync(currentUser.UserId, ct);
        if (profile is null)
            // Account created outside the invitations: nothing filled yet.
            return Result.Success(new MyProfileDto(string.Empty, currentUser.Email, null, null, null, false, false));

        return Result.Success(new MyProfileDto(profile.FullName, profile.Email?.Value ?? currentUser.Email,
            profile.Cpf?.Value, profile.Phone?.Value, profile.BirthDate, profile.IsComplete, profile.MustChangePassword));
    }
}

internal sealed class UpdateMyProfileHandler(IProfileRepository profiles, ICurrentUser currentUser, TimeProvider clock)
    : ICommandHandler<UpdateMyProfileCommand, Result>
{
    public async ValueTask<Result> Handle(UpdateMyProfileCommand command, CancellationToken ct)
    {
        var now = clock.GetUtcNow();

        Cpf? cpf = null;
        if (!string.IsNullOrWhiteSpace(command.Cpf))
        {
            var parsed = Cpf.Create(command.Cpf);
            if (parsed.IsFailure) return parsed;
            cpf = parsed.Value;
        }

        PhoneNumber? phone = null;
        if (!string.IsNullOrWhiteSpace(command.Phone))
        {
            var parsed = PhoneNumber.Create(command.Phone);
            if (parsed.IsFailure) return parsed;
            phone = parsed.Value;
        }

        var profile = await profiles.GetAsync(currentUser.UserId, ct);
        var isNew = profile is null;
        if (profile is null)
        {
            var created = Profile.Create(currentUser.UserId, command.FullName, now);
            if (created.IsFailure) return created;
            profile = created.Value;
            if (EmailAddress.Create(currentUser.Email) is { IsSuccess: true } email) profile.SetEmail(email.Value, now);
        }

        var updated = profile.UpdatePersonalData(command.FullName, cpf, phone, command.BirthDate, now);
        if (updated.IsFailure) return updated;

        if (isNew) await profiles.AddAsync(profile, ct);
        else await profiles.UpdateAsync(profile, ct);
        return Result.Success();
    }
}
