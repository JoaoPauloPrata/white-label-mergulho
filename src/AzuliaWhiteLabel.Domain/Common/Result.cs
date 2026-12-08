namespace AzuliaWhiteLabel.Domain.Common;

/// <summary>
/// Outcome of an operation that may fail by design. Expected failures travel as <see cref="Error"/>;
/// exceptions are reserved for bugs and infrastructure faults.
/// </summary>
public class Result : IResultFactory<Result>
{
    protected Result(bool isSuccess, Error error)
    {
        if (isSuccess == (error != Error.None))
            throw new ArgumentException("A success has no error and a failure must have one.", nameof(error));

        IsSuccess = isSuccess;
        Error = error;
    }

    public bool IsSuccess { get; }
    public bool IsFailure => !IsSuccess;
    public Error Error { get; }

    public static Result Success() => new(true, Error.None);
    public static Result Failure(Error error) => new(false, error);
    public static Result<T> Success<T>(T value) => new(value, true, Error.None);
    public static Result<T> Failure<T>(Error error) => new(default, false, error);

    static Result IResultFactory<Result>.Failure(Error error) => Failure(error);
}

public sealed class Result<T> : Result, IResultFactory<Result<T>>
{
    private readonly T? _value;

    internal Result(T? value, bool isSuccess, Error error) : base(isSuccess, error) => _value = value;

    public T Value => IsSuccess
        ? _value!
        : throw new InvalidOperationException("The value of a failed result cannot be accessed.");

    public static implicit operator Result<T>(Error error) => Failure<T>(error);

    static Result<T> IResultFactory<Result<T>>.Failure(Error error) => Failure<T>(error);
}

/// <summary>Lets generic code (e.g. pipeline behaviors) build a failed result of a known result type.</summary>
public interface IResultFactory<TSelf> where TSelf : Result
{
    static abstract TSelf Failure(Error error);
}
