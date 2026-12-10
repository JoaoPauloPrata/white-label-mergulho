using AzuliaWhiteLabel.Api.Http;
using AzuliaWhiteLabel.Domain.Common;
using Microsoft.AspNetCore.Http;

namespace AzuliaWhiteLabel.Api.Tests.Http;

public class ErrorProblemDetailsTests
{
    private readonly ErrorMessageCatalog _catalog = ErrorMessageCatalog.Load();

    [Theory]
    [InlineData(ErrorType.Validation, StatusCodes.Status400BadRequest)]
    [InlineData(ErrorType.NotFound, StatusCodes.Status404NotFound)]
    [InlineData(ErrorType.Conflict, StatusCodes.Status409Conflict)]
    [InlineData(ErrorType.Unauthorized, StatusCodes.Status401Unauthorized)]
    [InlineData(ErrorType.Forbidden, StatusCodes.Status403Forbidden)]
    [InlineData(ErrorType.BusinessRule, StatusCodes.Status422UnprocessableEntity)]
    public void Maps_error_type_to_status(ErrorType type, int status)
    {
        var problem = ErrorProblemDetails.Create(new Error("Test.Code", type), _catalog);

        Assert.Equal(status, problem.Status);
        Assert.Equal("Test.Code", problem.Extensions["code"]);
    }

    [Fact]
    public void Validation_error_lists_fields_in_camel_case_with_fallback_message()
    {
        var error = new ValidationError(
        [
            new FieldError("Address.ZipCode", "Test.Unknown", "CEP inválido."),
            new FieldError("Name", GeneralErrors.ValidationFailed.Code, "ignored")
        ]);

        var problem = Assert.IsType<HttpValidationProblemDetails>(ErrorProblemDetails.Create(error, _catalog));

        Assert.Equal(["CEP inválido."], problem.Errors["address.zipCode"]);
        Assert.Equal([_catalog.Resolve(GeneralErrors.ValidationFailed.Code)], problem.Errors["name"]);
        Assert.Equal(_catalog.Resolve(GeneralErrors.ValidationFailed.Code), problem.Title);
    }
}
