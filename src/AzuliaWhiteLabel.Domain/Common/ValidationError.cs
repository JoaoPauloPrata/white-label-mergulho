namespace AzuliaWhiteLabel.Domain.Common;

/// <summary>Input failed validation on one or more fields.</summary>
public sealed record ValidationError(IReadOnlyList<FieldError> Fields)
    : Error(GeneralErrors.ValidationFailed.Code, ErrorType.Validation);

/// <param name="Field">Name of the offending input field.</param>
/// <param name="Code">Error code resolved by the message catalog.</param>
/// <param name="FallbackMessage">Message used when the catalog has no entry for <paramref name="Code"/>.</param>
public sealed record FieldError(string Field, string Code, string FallbackMessage);
