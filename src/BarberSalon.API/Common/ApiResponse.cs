namespace BarberSalon.API.Common;

/// <summary>
/// Standard response envelope returned by every endpoint.
/// </summary>
/// <typeparam name="T">Type of the payload.</typeparam>
/// <param name="Data">The endpoint payload.</param>
/// <param name="Success">Whether the request succeeded.</param>
/// <param name="Message">Optional human-readable message.</param>
/// <param name="Errors">Optional list of validation or domain error details.</param>
public sealed record ApiResponse<T>(
    T Data,
    bool Success,
    string Message,
    IReadOnlyList<string>? Errors = null)
{
    /// <summary>Creates a success response wrapping the given payload.</summary>
    /// <param name="data">The payload to return.</param>
    /// <param name="message">Optional human-readable message.</param>
    public static ApiResponse<T> CreateSuccess(T data, string message = "") => new(data, true, message, null);

    /// <summary>Creates a failure response with the given message and optional error details.</summary>
    /// <param name="message">Human-readable failure summary.</param>
    /// <param name="errors">Optional structured validation/domain error messages.</param>
    public static ApiResponse<T?> CreateFailure(string message, IReadOnlyList<string>? errors = null)
        => new(default, false, message, errors);
}
