using AzuliaWhiteLabel.Domain.Common;
using Mediator;

namespace AzuliaWhiteLabel.Application.Access.Queries.GetMySchools;

/// <summary>Schools the current user can work on in this tenant (the active-school selector).</summary>
public sealed record GetMySchoolsQuery : IQuery<Result<MySchoolsDto>>;

/// <param name="HasPausedSchools">True when some membership exists only in paused schools (blocked screen).</param>
/// <param name="MustChangePassword">The frontend sends the user to the password change (the API already refuses the rest).</param>
/// <param name="ProfileComplete">False: the frontend sends the user to complete the profile (task 024).</param>
public sealed record MySchoolsDto(
    bool IsPlatformAdmin, bool IsTenantAdmin, IReadOnlyList<MySchoolDto> Schools, bool HasPausedSchools,
    bool MustChangePassword, bool ProfileComplete);

/// <param name="Role">camelCase role name, e.g. "manager".</param>
/// <param name="Permissions">camelCase permission names: the frontend hides what the API would refuse.</param>
public sealed record MySchoolDto(
    Guid Id, string Name, string Kind, string Role, bool SeesAllClasses, IReadOnlyList<string> Permissions);
