using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using BarberSalon.Application.Booking.Services;
using BarberSalon.Application.Salons.DTOs;
using BarberSalon.Domain.Booking.Entities;
using BarberSalon.Domain.Booking.Enums;
using BarberSalon.Domain.Salons.Entities;
using BarberSalon.Domain.Staff.Entities;

namespace BarberSalon.Application.Salons.Services;

/// <summary>
/// Computes real-time open status, formatted weekly hours, next available booking slots,
/// and validates/normalizes salon settings inputs using Asia/Tehran local time.
/// </summary>
internal static partial class SalonScheduleCalculator
{
    private static readonly TimeOnly DefaultWeekdayOpen = new(10, 0);
    private static readonly TimeOnly DefaultWeekdayClose = new(22, 30);
    private static readonly TimeOnly DefaultThursdayOpen = new(9, 0);
    private static readonly TimeOnly DefaultThursdayClose = new(23, 0);
    private static readonly TimeOnly SlotStart = new(9, 0);
    private static readonly TimeOnly SlotEnd = new(21, 0);

    public static (bool IsOpen, string OpenHoursText) ComputeOpenStatus(
        IReadOnlyList<SalonHour> hours,
        DateTime utcNow)
    {
        var tehranNow = SalonTime.FromUtc(utcNow);
        var today = tehranNow.DayOfWeek;
        var currentTime = TimeOnly.FromDateTime(tehranNow);

        var todayRule = ResolveDayRule(hours, today);
        if (todayRule.IsClosed || !todayRule.OpenTime.HasValue || !todayRule.CloseTime.HasValue)
        {
            var closedText = string.IsNullOrWhiteSpace(todayRule.Note)
                ? "امروز تعطیل است"
                : todayRule.Note!;
            return (false, closedText);
        }

        var open = todayRule.OpenTime.Value;
        var close = todayRule.CloseTime.Value;
        if (currentTime >= open && currentTime < close)
        {
            return (true, $"هم‌اکنون باز است • تا {ToPersianDigits(close.ToString("HH:mm", CultureInfo.InvariantCulture))}");
        }

        if (currentTime < open)
        {
            return (false, $"بسته است • بازگشایی {ToPersianDigits(open.ToString("HH:mm", CultureInfo.InvariantCulture))}");
        }

        return (false, "بسته است");
    }

    public static SalonWeeklyHoursDto BuildWeeklyHours(IReadOnlyList<SalonHour> hours)
    {
        var saturday = ResolveDayRule(hours, DayOfWeek.Saturday);
        var thursday = ResolveDayRule(hours, DayOfWeek.Thursday);
        var friday = ResolveDayRule(hours, DayOfWeek.Friday);

        return new SalonWeeklyHoursDto(
            FormatDayRule(saturday, "تعطیل"),
            FormatDayRule(thursday, "تعطیل"),
            FormatDayRule(friday, "صرفاً نوبت‌های ویژه داماد و VIP"));
    }

    public static string ComputeNextAvailableSlot(
        IReadOnlyList<StaffMember> salonStaff,
        IReadOnlyList<Appointment> todayAppointments,
        DateTime utcNow)
    {
        if (salonStaff.Count == 0)
            return string.Empty;

        var tehranNow = SalonTime.FromUtc(utcNow);
        var today = DateOnly.FromDateTime(tehranNow);
        var nowTime = TimeOnly.FromDateTime(tehranNow);

        var activeStaffIds = salonStaff.Select(s => s.Id).ToHashSet();
        var busyByStaff = todayAppointments
            .Where(a => a.TimeSlot.Date == today
                && activeStaffIds.Contains(a.StaffId)
                && a.Status is not (AppointmentStatus.Cancelled or AppointmentStatus.NoShow))
            .ToLookup(a => a.StaffId);

        for (var cursor = SlotStart; cursor <= SlotEnd; cursor = cursor.AddMinutes(30))
        {
            if (cursor <= nowTime)
                continue;

            var candidateEnd = cursor.AddMinutes(30);
            var hasFreeStaff = salonStaff.Any(st =>
                !busyByStaff[st.Id].Any(a => a.TimeSlot.StartTime < candidateEnd && cursor < a.TimeSlot.EndTime));

            if (hasFreeStaff)
            {
                return $"امروز {ToPersianDigits(cursor.ToString("HH:mm", CultureInfo.InvariantCulture))}";
            }
        }

        return $"فردا {ToPersianDigits(SlotStart.ToString("HH:mm", CultureInfo.InvariantCulture))}";
    }

    public static string ComputeNextSlotForStaff(
        Guid staffId,
        IReadOnlyList<Appointment> todayAppointments,
        DateTime utcNow)
    {
        var tehranNow = SalonTime.FromUtc(utcNow);
        var today = DateOnly.FromDateTime(tehranNow);
        var nowTime = TimeOnly.FromDateTime(tehranNow);

        var staffAppointments = todayAppointments
            .Where(a => a.StaffId == staffId
                && a.TimeSlot.Date == today
                && a.Status is not (AppointmentStatus.Cancelled or AppointmentStatus.NoShow))
            .ToList();

        for (var cursor = SlotStart; cursor <= SlotEnd; cursor = cursor.AddMinutes(30))
        {
            if (cursor <= nowTime)
                continue;

            var candidateEnd = cursor.AddMinutes(30);
            if (!staffAppointments.Any(a => a.TimeSlot.StartTime < candidateEnd && cursor < a.TimeSlot.EndTime))
            {
                return $"امروز {ToPersianDigits(cursor.ToString("HH:mm", CultureInfo.InvariantCulture))}";
            }
        }

        return $"فردا {ToPersianDigits(SlotStart.ToString("HH:mm", CultureInfo.InvariantCulture))}";
    }

    public static string NormalizePhoneDigits(string input)
    {
        if (string.IsNullOrWhiteSpace(input))
            return string.Empty;

        var sb = new StringBuilder(input.Length);
        foreach (var ch in input)
        {
            if (ch is >= '۰' and <= '۹')
                sb.Append((char)('0' + (ch - '۰')));
            else if (ch is >= '٠' and <= '٩')
                sb.Append((char)('0' + (ch - '٠')));
            else if (ch is >= '0' and <= '9')
                sb.Append(ch);
        }

        return sb.ToString();
    }

    public static bool IsValidIranianPhone(string input)
    {
        var normalized = NormalizePhoneDigits(input);
        return IranianPhoneRegex().IsMatch(normalized);
    }

    public static bool IsValidHttpUrl(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return false;

        return Uri.TryCreate(value.Trim(), UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
    }

    public static string ToPersianDigits(string value)
    {
        var sb = new StringBuilder(value.Length);
        foreach (var ch in value)
        {
            sb.Append(ch is >= '0' and <= '9' ? (char)('۰' + (ch - '0')) : ch);
        }

        return sb.ToString();
    }

    private static (bool IsClosed, TimeOnly? OpenTime, TimeOnly? CloseTime, string? Note) ResolveDayRule(
        IReadOnlyList<SalonHour> hours,
        DayOfWeek day)
    {
        var match = hours.FirstOrDefault(h => h.DayOfWeek == day);
        if (match is not null)
            return (match.IsClosed, match.OpenTime, match.CloseTime, match.Note);

        return day switch
        {
            DayOfWeek.Thursday => (false, DefaultThursdayOpen, DefaultThursdayClose, null),
            DayOfWeek.Friday => (true, null, null, "صرفاً نوبت‌های ویژه داماد و VIP"),
            _ => (false, DefaultWeekdayOpen, DefaultWeekdayClose, null)
        };
    }

    private static string FormatDayRule(
        (bool IsClosed, TimeOnly? OpenTime, TimeOnly? CloseTime, string? Note) rule,
        string fallbackClosed)
    {
        if (rule.IsClosed || !rule.OpenTime.HasValue || !rule.CloseTime.HasValue)
            return string.IsNullOrWhiteSpace(rule.Note) ? fallbackClosed : rule.Note!;

        var open = ToPersianDigits(rule.OpenTime.Value.ToString("HH:mm", CultureInfo.InvariantCulture));
        var close = ToPersianDigits(rule.CloseTime.Value.ToString("HH:mm", CultureInfo.InvariantCulture));
        return $"{open} الی {close}";
    }

    [GeneratedRegex("^0[0-9]{10}$")]
    private static partial Regex IranianPhoneRegex();
}
