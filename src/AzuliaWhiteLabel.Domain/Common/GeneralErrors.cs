namespace AzuliaWhiteLabel.Domain.Common;

public static class GeneralErrors
{
    public static readonly Error ValidationFailed = Error.Validation("General.ValidationFailed");
    public static readonly Error Unexpected = Error.BusinessRule("General.Unexpected");
}
