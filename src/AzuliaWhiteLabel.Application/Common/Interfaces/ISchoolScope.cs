using AzuliaWhiteLabel.Domain.Access;

namespace AzuliaWhiteLabel.Application.Common.Interfaces;

/// <summary>
/// School the request works on, already checked by the API against the memberships of the current user
/// (active membership, school of this tenant, school not paused, permission of the endpoint). Repositories and
/// queries over school data take the school from here, never from the request body.
/// </summary>
public interface ISchoolScope
{
    bool HasSchool { get; }

    /// <summary>Throws when the endpoint does not work on a school.</summary>
    Guid SchoolId { get; }

    Role Role { get; }

    /// <summary>False for teachers and for coordinators limited to the classes they supervise.</summary>
    bool SeesEveryClass { get; }

    bool Has(Permission permission);
}
