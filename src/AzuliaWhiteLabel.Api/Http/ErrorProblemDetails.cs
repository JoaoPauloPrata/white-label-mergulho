using System.Text.Json;
using AzuliaWhiteLabel.Domain.Branding;
using AzuliaWhiteLabel.Domain.Common;
using Microsoft.AspNetCore.Mvc;

namespace AzuliaWhiteLabel.Api.Http;

internal static class ErrorProblemDetails
{
    /// <param name="vocabulary">Terms of the request tenant: catalog messages may carry term markers (task 018).</param>
    public static ProblemDetails Create(Error error, ErrorMessageCatalog catalog, Vocabulary? vocabulary = null)
    {
        var problem = error is ValidationError validation
            ? new HttpValidationProblemDetails(FieldMessages(validation, catalog, vocabulary ?? Vocabulary.Default))
            : new ProblemDetails();

        problem.Status = StatusCode(error.Type);
        problem.Title = (vocabulary ?? Vocabulary.Default).Render(catalog.Resolve(error.Code));
        problem.Extensions["code"] = error.Code;

        return problem;
    }

    public static int StatusCode(ErrorType type) => type switch
    {
        ErrorType.Validation => StatusCodes.Status400BadRequest,
        ErrorType.NotFound => StatusCodes.Status404NotFound,
        ErrorType.Conflict => StatusCodes.Status409Conflict,
        ErrorType.Unauthorized => StatusCodes.Status401Unauthorized,
        ErrorType.Forbidden => StatusCodes.Status403Forbidden,
        ErrorType.BusinessRule => StatusCodes.Status422UnprocessableEntity,
        _ => StatusCodes.Status500InternalServerError
    };

    private static Dictionary<string, string[]> FieldMessages(
        ValidationError error, ErrorMessageCatalog catalog, Vocabulary vocabulary)
        => error.Fields
            .GroupBy(f => ToCamelCasePath(f.Field))
            .ToDictionary(
                g => g.Key,
                g => g.Select(f => vocabulary.Render(catalog.TryResolve(f.Code) ?? f.FallbackMessage)).ToArray());

    // "Address.ZipCode" -> "address.zipCode", matching the JSON the client sent.
    private static string ToCamelCasePath(string field)
        => string.Join('.', field.Split('.').Select(JsonNamingPolicy.CamelCase.ConvertName));
}
