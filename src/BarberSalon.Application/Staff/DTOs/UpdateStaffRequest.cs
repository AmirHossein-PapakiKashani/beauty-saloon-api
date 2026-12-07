namespace BarberSalon.Application.Staff.DTOs;

/// <summary>
/// Input model for updating an existing staff member.
/// </summary>
public record UpdateStaffRequest(
    string Name,
    string Slug,
    string Phone,
    string Bio,
    string Role,
    int YearsExperience,
    List<string>? Specialties = null,
    List<Guid>? Services = null,
    Guid? UserId = null,
    string? WorkingHoursJson = null,
    Dictionary<Guid, decimal>? ServicePrices = null,
    string? AvatarUrl = null,
    decimal? DefaultCommissionRate = null,
    Dictionary<Guid, decimal>? ServiceCommissionRates = null,
    Guid? SalonId = null,
    decimal? SalonScore = null
);
