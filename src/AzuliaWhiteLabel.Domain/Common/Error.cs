namespace AzuliaWhiteLabel.Domain.Common;

/// <summary>
/// A failure identified by a stable code (e.g. "Tenant.NotFound").
/// The code is the contract: the text shown to the user lives in the API's message catalog,
/// never in the domain. Declare errors as static fields of a feature's <c>*Errors</c> class.
/// </summary>
public record Error(string Code, ErrorType Type)
{
    public static readonly Error None = new(string.Empty, ErrorType.BusinessRule);

    public static Error Validation(string code) => new(code, ErrorType.Validation);
    public static Error BusinessRule(string code) => new(code, ErrorType.BusinessRule);
    public static Error NotFound(string code) => new(code, ErrorType.NotFound);
    public static Error Conflict(string code) => new(code, ErrorType.Conflict);
    public static Error Unauthorized(string code) => new(code, ErrorType.Unauthorized);
    public static Error Forbidden(string code) => new(code, ErrorType.Forbidden);
}
