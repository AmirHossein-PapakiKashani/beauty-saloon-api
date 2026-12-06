using BarberSalon.Domain.Common;

namespace BarberSalon.Domain.Salons.Entities;

/// <summary>
/// Represents operating hours for a specific day of the week at a salon.
/// </summary>
public sealed class SalonHour : BaseEntity
{
    private const int MaxNoteLength = 200;

    /// <summary>Identifier of the salon these hours belong to.</summary>
    public Guid SalonId { get; private set; }

    /// <summary>Day of the week.</summary>
    public DayOfWeek DayOfWeek { get; private set; }

    /// <summary>Opening time in salon local time (Asia/Tehran), null when closed.</summary>
    public TimeOnly? OpenTime { get; private set; }

    /// <summary>Closing time in salon local time (Asia/Tehran), null when closed.</summary>
    public TimeOnly? CloseTime { get; private set; }

    /// <summary>Whether the salon is closed on this day.</summary>
    public bool IsClosed { get; private set; }

    /// <summary>Optional explanatory note (e.g. appointment-only VIP Fridays).</summary>
    public string? Note { get; private set; }

    private SalonHour() : base() { }

    private SalonHour(
        Guid salonId,
        DayOfWeek dayOfWeek,
        TimeOnly? openTime,
        TimeOnly? closeTime,
        bool isClosed,
        string? note)
        : base()
    {
        SalonId = salonId;
        DayOfWeek = dayOfWeek;
        OpenTime = isClosed ? null : openTime;
        CloseTime = isClosed ? null : closeTime;
        IsClosed = isClosed;
        Note = NormalizeNote(note);
    }

    /// <summary>Creates a validated <see cref="SalonHour"/> entry.</summary>
    public static SalonHour Create(
        Guid salonId,
        DayOfWeek dayOfWeek,
        TimeOnly? openTime,
        TimeOnly? closeTime,
        bool isClosed,
        string? note = null)
    {
        Validate(salonId, openTime, closeTime, isClosed, note);
        return new SalonHour(salonId, dayOfWeek, openTime, closeTime, isClosed, note);
    }

    /// <summary>Updates the open/close schedule for this day.</summary>
    public void Update(TimeOnly? openTime, TimeOnly? closeTime, bool isClosed, string? note = null)
    {
        Validate(SalonId, openTime, closeTime, isClosed, note);
        OpenTime = isClosed ? null : openTime;
        CloseTime = isClosed ? null : closeTime;
        IsClosed = isClosed;
        Note = NormalizeNote(note);
        Touch();
    }

    private static string? NormalizeNote(string? note)
        => string.IsNullOrWhiteSpace(note) ? null : note.Trim();

    private static void Validate(
        Guid salonId,
        TimeOnly? openTime,
        TimeOnly? closeTime,
        bool isClosed,
        string? note)
    {
        if (salonId == Guid.Empty)
            throw new DomainException("SalonId is required.");

        if (!isClosed)
        {
            if (!openTime.HasValue || !closeTime.HasValue)
                throw new DomainException("OpenTime and CloseTime are required when the salon is open.");

            if (closeTime.Value <= openTime.Value)
                throw new DomainException("CloseTime must be after OpenTime.");
        }

        if (!string.IsNullOrWhiteSpace(note) && note.Trim().Length > MaxNoteLength)
            throw new DomainException($"Salon hour note cannot exceed {MaxNoteLength} characters.");
    }
}
