namespace BarberSalon.Application.Common.Exceptions;

/// <summary>
/// Exception thrown when an operation exceeds its allowed rate limit or cooldown window.
/// </summary>
public sealed class RateLimitException : Exception
{
    public int RetryAfterSeconds { get; }

    public RateLimitException(string message, int retryAfterSeconds)
        : base(message)
    {
        RetryAfterSeconds = retryAfterSeconds;
    }
}
