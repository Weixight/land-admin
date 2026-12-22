namespace LandAdmin.Application.Common.Models;

public enum ErrorKind { Validation, BadRequest, Unauthorized, Forbidden, NotFound, Conflict, Locked, TooManyRequests }

/// <summary>Why a use case could not do what was asked. The API turns it into a problem response.</summary>
public sealed record Error(ErrorKind Kind, string Title, string Detail, IReadOnlyDictionary<string, string[]>? Fields = null)
{
    public static Error Validation(string field, string message) =>
        new(ErrorKind.Validation, "Validation failed", message, new Dictionary<string, string[]> { [field] = [message] });

    public static Error Validation(IReadOnlyDictionary<string, string[]> fields) =>
        new(ErrorKind.Validation, "Validation failed", fields.Values.SelectMany(v => v).FirstOrDefault() ?? "", fields);

    public static Error BadRequest(string detail) => new(ErrorKind.BadRequest, "Bad request", detail);
    public static Error Unauthorized(string detail = "Sign in again.") => new(ErrorKind.Unauthorized, "Unauthorized", detail);
    public static Error Forbidden(string detail) => new(ErrorKind.Forbidden, "Forbidden", detail);
    public static Error NotFound(string detail) => new(ErrorKind.NotFound, "Not found", detail);
    public static Error Conflict(string detail) => new(ErrorKind.Conflict, "Conflict", detail);
}

/// <summary>The outcome of a use case with no value to return.</summary>
public readonly record struct Result(Error? Error)
{
    public bool Succeeded => Error is null;
    public static Result Ok() => new(null);
    public static implicit operator Result(Error error) => new(error);
}

/// <summary>The outcome of a use case: a value, or the reason there is none.</summary>
public readonly record struct Result<T>(T? Value, Error? Error)
{
    public bool Succeeded => Error is null;
    public static implicit operator Result<T>(T value) => new(value, null);
    public static implicit operator Result<T>(Error error) => new(default, error);
}
