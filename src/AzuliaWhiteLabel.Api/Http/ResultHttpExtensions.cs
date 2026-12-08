using AzuliaWhiteLabel.Domain.Common;

namespace AzuliaWhiteLabel.Api.Http;

public static class ResultHttpExtensions
{
    public static IResult ToHttpResult<T>(this Result<T> result)
        => result.IsSuccess ? TypedResults.Ok(result.Value) : new ErrorHttpResult(result.Error);

    public static IResult ToHttpResult(this Result result)
        => result.IsSuccess ? TypedResults.NoContent() : new ErrorHttpResult(result.Error);
}

/// <summary>Writes a failed <see cref="Result"/> as ProblemDetails, with the PT-BR message from the catalog.</summary>
internal sealed class ErrorHttpResult(Error error) : IResult
{
    public Task ExecuteAsync(HttpContext httpContext)
    {
        var catalog = httpContext.RequestServices.GetRequiredService<ErrorMessageCatalog>();
        return TypedResults.Problem(ErrorProblemDetails.Create(error, catalog)).ExecuteAsync(httpContext);
    }
}
