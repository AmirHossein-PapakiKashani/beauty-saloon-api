namespace BarberSalon.Application.Common.Exceptions;

/// <summary>
/// Exception thrown when an authenticated user is not permitted to perform an action.
/// </summary>
public sealed class ForbiddenException : Exception
{
    public ForbiddenException(string message)
        : base(message)
    {
    }
}
