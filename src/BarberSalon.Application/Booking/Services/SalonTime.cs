namespace BarberSalon.Application.Booking.Services;

internal static class SalonTime
{
    private static readonly TimeZoneInfo TimeZone = TimeZoneInfo.FindSystemTimeZoneById("Asia/Tehran");

    internal static DateTime FromUtc(DateTime utcNow) => TimeZoneInfo.ConvertTimeFromUtc(utcNow, TimeZone);
}
