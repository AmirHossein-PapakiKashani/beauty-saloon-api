namespace BarberSalon.Application.Common.Exceptions;

/// <summary>
/// Thrown when business input data fails validation at the application layer.
/// </summary>
public sealed class ValidationException : Exception
{
    /// <summary>Optional list of field-level validation error messages.</summary>
    public IReadOnlyList<string>? Errors { get; }

    /// <summary>Creates a validation exception with the given message and optional error list.</summary>
    /// <param name="message">Human-readable description of the validation failure.</param>
    /// <param name="errors">Optional structured list of validation errors.</param>
    public ValidationException(string message, IReadOnlyList<string>? errors = null) : base(message)
    {
        Errors = errors;
    }
}
