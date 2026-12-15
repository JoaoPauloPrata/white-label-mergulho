using AzuliaWhiteLabel.Domain.Common;

namespace AzuliaWhiteLabel.Domain.Schools;

public static class SchoolErrors
{
    public static readonly Error NameInvalid = Error.Validation("School.NameInvalid");
    public static readonly Error CityInvalid = Error.Validation("School.CityInvalid");
    public static readonly Error StateInvalid = Error.Validation("School.StateInvalid");
    public static readonly Error ZipCodeInvalid = Error.Validation("School.ZipCodeInvalid");
    public static readonly Error NameAlreadyUsed = Error.Conflict("School.NameAlreadyUsed");
    public static readonly Error NotFound = Error.NotFound("School.NotFound");
    public static readonly Error AlreadyPaused = Error.BusinessRule("School.AlreadyPaused");
    public static readonly Error NotPaused = Error.BusinessRule("School.NotPaused");
}
