using AzuliaWhiteLabel.Application.Access;
using AzuliaWhiteLabel.Application.Common.Interfaces;
using AzuliaWhiteLabel.Domain.Access;

namespace AzuliaWhiteLabel.Api.Access;

/// <summary>School of the current request, set once by <see cref="AccessMiddleware"/>.</summary>
internal sealed class RequestSchoolScope : ISchoolScope
{
    private SchoolAccess? _access;

    public bool HasSchool => _access is not null;

    public Guid SchoolId => Access.SchoolId;

    public Role Role => Access.Role;

    public bool SeesEveryClass => Access.SeesEveryClass;

    public bool Has(Permission permission) => RolePermissions.Has(Access.Role, permission);

    public void Set(SchoolAccess access)
    {
        if (_access is not null)
            throw new InvalidOperationException("The request school is already set.");

        _access = access;
    }

    private SchoolAccess Access => _access
        ?? throw new InvalidOperationException("This endpoint does not work on a school (no RequireSchool policy).");
}
