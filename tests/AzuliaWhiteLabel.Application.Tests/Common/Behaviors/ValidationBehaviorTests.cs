using AzuliaWhiteLabel.Application.Common.Behaviors;
using AzuliaWhiteLabel.Domain.Common;
using FluentValidation;
using Mediator;

namespace AzuliaWhiteLabel.Application.Tests.Common.Behaviors;

public class ValidationBehaviorTests
{
    public sealed record SampleCommand(string Name) : ICommand<Result<string>>;

    private sealed class SampleValidator : AbstractValidator<SampleCommand>
    {
        public SampleValidator() => RuleFor(c => c.Name).NotEmpty().WithErrorCode("Sample.NameRequired");
    }

    [Fact]
    public async Task Invalid_message_short_circuits_with_validation_error()
    {
        var behavior = new ValidationBehavior<SampleCommand, Result<string>>([new SampleValidator()]);
        var handlerCalled = false;

        var result = await behavior.Handle(new SampleCommand(""), (_, _) =>
        {
            handlerCalled = true;
            return ValueTask.FromResult(Result.Success("ok"));
        }, CancellationToken.None);

        Assert.False(handlerCalled);
        var error = Assert.IsType<ValidationError>(result.Error);
        var field = Assert.Single(error.Fields);
        Assert.Equal("Name", field.Field);
        Assert.Equal("Sample.NameRequired", field.Code);
        Assert.False(string.IsNullOrWhiteSpace(field.FallbackMessage));
    }

    [Fact]
    public async Task Valid_message_reaches_handler()
    {
        var behavior = new ValidationBehavior<SampleCommand, Result<string>>([new SampleValidator()]);

        var result = await behavior.Handle(new SampleCommand("Ana"),
            (_, _) => ValueTask.FromResult(Result.Success("ok")), CancellationToken.None);

        Assert.Equal("ok", result.Value);
    }
}
