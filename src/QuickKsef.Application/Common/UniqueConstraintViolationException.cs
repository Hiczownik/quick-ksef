namespace QuickKsef.Application.Common;

/// <summary>
/// Saving broke a unique index, usually because two requests did the same thing at the same moment.
/// Infrastructure translates the database-specific error into this, so use cases don't depend on SQL Server.
/// </summary>
public sealed class UniqueConstraintViolationException : Exception
{
    public UniqueConstraintViolationException()
    {
    }

    public UniqueConstraintViolationException(string message) : base(message)
    {
    }

    public UniqueConstraintViolationException(string message, Exception innerException) : base(message, innerException)
    {
    }
}
