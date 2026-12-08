using AzuliaWhiteLabel.Domain.Common;
using FluentValidation;
using Mediator;

namespace AzuliaWhiteLabel.Application.Common.Behaviors;

/// <summary>
/// Runs every validator of the message and short-circuits with a <see cref="ValidationError"/>.
/// Validators set <c>WithErrorCode</c> from a feature's <c>*Errors</c> class so the API can resolve the
/// PT-BR message; the FluentValidation message is only a fallback.
/// </summary>
internal sealed class ValidationBehavior<TMessage, TResponse>(IEnumerable<IValidator<TMessage>> validators)
    : IPipelineBehavior<TMessage, TResponse>
    where TMessage : IMessage
    where TResponse : Result, IResultFactory<TResponse>
{
    public async ValueTask<TResponse> Handle(
        TMessage message, MessageHandlerDelegate<TMessage, TResponse> next, CancellationToken cancellationToken)
    {
        var fields = new List<FieldError>();
        foreach (var validator in validators)
        {
            var result = await validator.ValidateAsync(message, cancellationToken);
            fields.AddRange(result.Errors.Select(f => new FieldError(f.PropertyName, f.ErrorCode, f.ErrorMessage)));
        }

        return fields.Count == 0
            ? await next(message, cancellationToken)
            : TResponse.Failure(new ValidationError(fields));
    }
}
