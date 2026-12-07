namespace BarberSalon.Application.Auth.DTOs;

/// <summary>
/// Request model for dispatching a phone OTP verification code.
/// </summary>
/// <param name="PhoneNumber">The recipient mobile phone number.</param>
/// <param name="Mode">Optional auth mode ("login" or "register").</param>
/// <param name="Role">Optional desired registration role.</param>
public sealed record SendOtpRequest(string PhoneNumber, string? Mode = null, string? Role = null);
