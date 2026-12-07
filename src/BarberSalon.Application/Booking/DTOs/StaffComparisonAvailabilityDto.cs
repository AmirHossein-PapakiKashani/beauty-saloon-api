namespace BarberSalon.Application.Booking.DTOs;

/// <summary>
/// Comparison row showing an eligible staff member's scores, customer satisfaction,
/// bundled pricing/duration, and conflict-free time slots for a date and selected services.
/// </summary>
public sealed record StaffComparisonAvailabilityDto(
    Guid StaffId,
    string Name,
    string Slug,
    string Role,
    string Bio,
    int YearsExperience,
    string? AvatarUrl,
    decimal? SalonScore,
    decimal? CustomerRatingAverage,
    int CustomerReviewCount,
    decimal TotalPrice,
    int TotalDurationMinutes,
    List<TimeSlotDto> TimeSlots,
    List<string> AvailableTimes,
    bool IsEligibleForAllServices = true
);
