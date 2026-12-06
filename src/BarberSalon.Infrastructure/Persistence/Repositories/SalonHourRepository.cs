using BarberSalon.Domain.Salons.Entities;
using BarberSalon.Domain.Salons.Repositories;
using Microsoft.EntityFrameworkCore;

namespace BarberSalon.Infrastructure.Persistence.Repositories;

/// <summary>
/// EF Core repository for managing weekly operating hours of salons.
/// </summary>
public class SalonHourRepository : ISalonHourRepository
{
    private readonly AppDbContext _context;

    public SalonHourRepository(AppDbContext context)
    {
        _context = context;
    }

    public async Task<IReadOnlyList<SalonHour>> GetBySalonIdAsync(Guid salonId, CancellationToken ct = default)
    {
        return await _context.SalonHours
            .AsNoTracking()
            .Where(h => h.SalonId == salonId)
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<SalonHour>> GetBySalonIdsAsync(
        IReadOnlyCollection<Guid> salonIds,
        CancellationToken ct = default)
    {
        if (salonIds.Count == 0)
            return Array.Empty<SalonHour>();

        return await _context.SalonHours
            .AsNoTracking()
            .Where(h => salonIds.Contains(h.SalonId))
            .ToListAsync(ct);
    }

    public async Task ReplaceForSalonAsync(
        Guid salonId,
        IReadOnlyList<SalonHour> hours,
        CancellationToken ct = default)
    {
        var existing = await _context.SalonHours
            .Where(h => h.SalonId == salonId)
            .ToListAsync(ct);

        if (existing.Count > 0)
        {
            _context.SalonHours.RemoveRange(existing);
        }

        if (hours.Count > 0)
        {
            await _context.SalonHours.AddRangeAsync(hours, ct);
        }

        await _context.SaveChangesAsync(ct);
    }
}
