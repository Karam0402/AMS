using Ams.SharedKernel.Results;

namespace Ams.Infrastructure.Data.Sql;

/// <summary>
/// Converts SQL Server errors into AMS business errors.
/// Stored procedures raise business errors with <c>THROW &lt;number&gt;, 'CODE|Message', 1</c>, where the number range sets the category:
/// 50001-50999 validation, 51000-51999 not found, 52000-52999 conflict, 53000-53999 forbidden, other 5xxxx business failure.
/// </summary>
public static class SqlErrorTranslator
{
    private const int UniqueIndexViolation = 2601;
    private const int UniqueConstraintViolation = 2627;
    private const int ForeignKeyViolation = 547;
    private const int RowLevelSecurityBlocked = 33504;

    public static bool IsBusinessError(int number) => number is >= 50001 and <= 59999;

    /// <summary>Returns a business error, or null when the SQL error is a technical failure that must not be shown to users.</summary>
    public static Error? Translate(int number, string message)
    {
        if (IsBusinessError(number))
        {
            var (code, text) = Split(message);
            return number switch
            {
                <= 50999 => Error.Validation(code, text),
                <= 51999 => Error.NotFound(code, text),
                <= 52999 => Error.Conflict(code, text),
                <= 53999 => Error.Forbidden(code, text),
                _ => Error.Failure(code, text),
            };
        }

        return number switch
        {
            UniqueIndexViolation or UniqueConstraintViolation => Error.Conflict("DUPLICATE_RECORD", "A record with the same unique value already exists."),
            ForeignKeyViolation => Error.Conflict("RELATED_RECORD_CONFLICT", "The operation conflicts with a related record."),
            RowLevelSecurityBlocked => Error.Forbidden("TENANT_ACCESS_DENIED", "The record does not belong to your organisation."),
            _ => null,
        };
    }

    private static (string Code, string Message) Split(string message)
    {
        var separator = message.IndexOf('|', StringComparison.Ordinal);
        if (separator <= 0)
        {
            return ("BUSINESS_RULE", message);
        }

        return (message[..separator].Trim(), message[(separator + 1)..].Trim());
    }
}
