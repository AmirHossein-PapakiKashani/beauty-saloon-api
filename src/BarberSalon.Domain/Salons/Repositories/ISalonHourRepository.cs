using BarberSalon.Domain.Salons.Entities;

namespace BarberSalon.Domain.Salons.Repositories;

/// <summary>
/// Repository contract for managing weekly operating hours of salons.
/// </summary>
public interface ISalonHourRepository
{
    /// <summary>Returns all weekly hour records for a given salon.</summary>
    Task<IReadOnlyList<SalonHour>> GetBySalonIdAsync(Guid salonId, CancellationToken ct = default);

    /// <summary>Returns all weekly hour records for the specified salons.</summary>
    Task<IReadOnlyList<SalonHour>> GetBySalonIdsAsync(IReadOnlyCollection<Guid> salonIds, CancellationToken ct = default);

    /// <summary>Replaces all weekly hour records for the specified salon.</summary>
    Task ReplaceForSalonAsync(Guid salonId, IReadOnlyList<SalonHour> hours, CancellationToken ct = default);
}
