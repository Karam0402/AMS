namespace Ams.SharedKernel.Results;

/// <summary>Category of a business error. Drives the HTTP status code returned to clients.</summary>
public enum ErrorType
{
    Validation,
    NotFound,
    Conflict,
    Forbidden,
    Unauthorized,
    TooManyRequests,
    Failure,
}

/// <summary>A business error with a stable machine-readable code.</summary>
public sealed record Error(string Code, string Message, ErrorType Type = ErrorType.Failure, string? Field = null)
{
    public static Error Validation(string code, string message, string? field = null) => new(code, message, ErrorType.Validation, field);
    public static Error NotFound(string code, string message) => new(code, message, ErrorType.NotFound);
    public static Error Conflict(string code, string message) => new(code, message, ErrorType.Conflict);
    public static Error Forbidden(string code, string message) => new(code, message, ErrorType.Forbidden);
    public static Error Unauthorized(string code, string message) => new(code, message, ErrorType.Unauthorized);
    public static Error TooManyRequests(string code, string message) => new(code, message, ErrorType.TooManyRequests);
    public static Error Failure(string code, string message) => new(code, message, ErrorType.Failure);
}
