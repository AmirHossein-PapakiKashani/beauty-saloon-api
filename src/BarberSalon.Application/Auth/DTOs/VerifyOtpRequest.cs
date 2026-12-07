namespace BarberSalon.Application.Auth.DTOs;

/// <summary>
/// Request payload containing phone number and 5-digit verification code.
/// </summary>
/// <param name="PhoneNumber">The recipient mobile phone number.</param>
/// <param name="Code">The 5-digit OTP verification code.</param>
/// <param name="Mode">Optional auth mode ("login" or "register").</param>
/// <param name="Role">Optional desired role on registration ("customer", "staff", "admin").</param>
public sealed record VerifyOtpRequest(string PhoneNumber, string Code, string? Mode = null, string? Role = null);
