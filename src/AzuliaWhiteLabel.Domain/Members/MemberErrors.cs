using AzuliaWhiteLabel.Domain.Common;

namespace AzuliaWhiteLabel.Domain.Members;

public static class MemberErrors
{
    public static readonly Error NotFound = Error.NotFound("Member.NotFound");
    public static readonly Error AlreadyInSchool = Error.Conflict("Member.AlreadyInSchool");
    public static readonly Error NotInSchool = Error.NotFound("Member.NotInSchool");
    public static readonly Error CannotChangeOwnAccess = Error.BusinessRule("Member.CannotChangeOwnAccess");
}
