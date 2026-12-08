using AzuliaWhiteLabel.Domain.Common;

namespace AzuliaWhiteLabel.Domain.Tests.Common;

public class ResultTests
{
    private static readonly Error SomeError = Error.NotFound("Test.NotFound");

    [Fact]
    public void Success_has_value_and_no_error()
    {
        var result = Result.Success(42);

        Assert.True(result.IsSuccess);
        Assert.Equal(42, result.Value);
        Assert.Equal(Error.None, result.Error);
    }

    [Fact]
    public void Failure_carries_error_and_hides_value()
    {
        var result = Result.Failure<int>(SomeError);

        Assert.True(result.IsFailure);
        Assert.Equal(SomeError, result.Error);
        Assert.Throws<InvalidOperationException>(() => result.Value);
    }

    [Fact]
    public void Failure_without_error_is_rejected()
    {
        Assert.Throws<ArgumentException>(() => Result.Failure(Error.None));
    }

    [Fact]
    public void Error_converts_implicitly_to_failed_result()
    {
        Result<string> result = SomeError;

        Assert.True(result.IsFailure);
        Assert.Equal(SomeError, result.Error);
    }

    [Fact]
    public void Validation_error_uses_general_code()
    {
        var error = new ValidationError([new FieldError("Name", "Test.NameRequired", "Required")]);

        Assert.Equal(GeneralErrors.ValidationFailed.Code, error.Code);
        Assert.Equal(ErrorType.Validation, error.Type);
    }
}
