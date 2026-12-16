using System.Text.Json;
using AzuliaWhiteLabel.Application.Common.Interfaces;
using AzuliaWhiteLabel.Domain.Access;
using AzuliaWhiteLabel.Domain.Common;
using Mediator;

namespace AzuliaWhiteLabel.Application.Access.Queries.GetMySchools;

internal sealed class GetMySchoolsHandler(ICurrentUser currentUser, IAccessQueries access)
    : IQueryHandler<GetMySchoolsQuery, Result<MySchoolsDto>>
{
    public async ValueTask<Result<MySchoolsDto>> Handle(GetMySchoolsQuery query, CancellationToken ct)
    {
        var userAccess = await access.GetUserAccessAsync(currentUser.UserId, ct);

        var schools = userAccess.Schools
            .Where(s => s.IsActive)
            .OrderBy(s => s.SchoolName, StringComparer.CurrentCulture)
            .Select(s => new MySchoolDto(
                s.SchoolId,
                s.SchoolName,
                Name(s.SchoolKind.ToString()),
                Name(s.Role.ToString()),
                s.SeesAllClasses,
                RolePermissions.For(s.Role).Select(p => Name(p.ToString())).ToList()))
            .ToList();

        return Result.Success(new MySchoolsDto(
            userAccess.IsPlatformAdmin,
            userAccess.IsTenantAdmin,
            schools,
            HasPausedSchools: userAccess.Schools.Any(s => !s.IsActive),
            userAccess.MustChangePassword,
            userAccess.ProfileComplete));
    }

    private static string Name(string value) => JsonNamingPolicy.CamelCase.ConvertName(value);
}
