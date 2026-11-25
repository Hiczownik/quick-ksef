namespace QuickKsef.Domain.Common;

public enum ErrorType
{
    Validation,
    Unauthorized,
    NotFound,
    Conflict,

    /// <summary>An external service (e.g. a government API) didn't answer properly.</summary>
    Unavailable,
}

/// <summary>An expected failure, such as wrong credentials or a duplicate email.</summary>
/// <param name="Code">Stable machine-readable code, e.g. "Auth.InvalidCredentials".</param>
/// <param name="Details">Field-level messages for validation errors.</param>
public sealed record Error(
    string Code,
    string Message,
    ErrorType Type,
    IReadOnlyDictionary<string, string[]>? Details = null);

/// <summary>
/// Outcome of an operation that can fail in an expected way.
/// Exceptions stay reserved for bugs and infrastructure failures.
/// </summary>
public class Result
{
    protected Result(Error? error) => Error = error;

    public Error? Error { get; }

    public bool IsSuccess => Error is null;

    public static Result Success() => new(null);

    public static Result Failure(Error error) => new(error);

    public static implicit operator Result(Error error) => Failure(error);
}

public sealed class Result<T> : Result
{
    private readonly T? _value;

    private Result(T value) : base(null) => _value = value;

    private Result(Error error) : base(error) { }

    public T Value => IsSuccess
        ? _value!
        : throw new InvalidOperationException("A failed result has no value.");

    public static Result<T> Success(T value) => new(value);

    public static new Result<T> Failure(Error error) => new(error);

    public static implicit operator Result<T>(T value) => Success(value);

    public static implicit operator Result<T>(Error error) => Failure(error);
}
