using AzuliaWhiteLabel.Domain.Common;

namespace AzuliaWhiteLabel.Domain.Profiles;

public static class ProfileErrors
{
    public static readonly Error NameInvalid = Error.Validation("Profile.NameInvalid");
    public static readonly Error BirthDateInvalid = Error.Validation("Profile.BirthDateInvalid");
    public static readonly Error NotFound = Error.NotFound("Profile.NotFound");
}
