namespace Ams.SharedKernel.Results;

/// <summary>
/// Raised when a business rule fails deep in the stack (for example a stored procedure THROW).
/// The global exception handler converts it to the standard API envelope.
/// </summary>
public sealed class AmsException : Exception
{
    public AmsException(Error error, Exception? innerException = null)
        : base(error.Message, innerException)
    {
        Error = error;
    }

    public AmsException()
        : this(Error.Failure("UNKNOWN", "An unknown error occurred."))
    {
    }

    public AmsException(string message)
        : this(Error.Failure("UNKNOWN", message))
    {
    }

    public AmsException(string message, Exception innerException)
        : this(Error.Failure("UNKNOWN", message), innerException)
    {
    }

    public Error Error { get; }
}
