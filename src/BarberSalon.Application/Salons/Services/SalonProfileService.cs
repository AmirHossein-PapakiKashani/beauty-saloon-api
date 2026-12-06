using BarberSalon.Application.Common.Exceptions;
using BarberSalon.Application.Portfolio.Interfaces;
using BarberSalon.Application.Portfolio.Services;
using BarberSalon.Application.Reviews.Interfaces;
using BarberSalon.Application.SalonServices.Interfaces;
using BarberSalon.Application.SalonServices.Services;
using BarberSalon.Application.Salons.DTOs;
using BarberSalon.Application.Staff.Interfaces;
using BarberSalon.Application.Staff.Services;
using BarberSalon.Domain.Salons.Entities;
using BarberSalon.Domain.Salons.Repositories;

namespace BarberSalon.Application.Salons.Services;

/// <summary>
/// Application service providing public salon discovery, full salon profile aggregation,
/// and salon profile updates.
/// </summary>
public sealed class SalonProfileService
{
    private readonly ISalonRepository _salonRepository;
    private readonly ISalonServiceRepository _salonServiceRepository;
    private readonly IStaffRepository _staffRepository;
    private readonly IPortfolioRepository _portfolioRepository;
    private readonly IReviewRepository _reviewRepository;

    /// <summary>Initializes a new instance of <see cref="SalonProfileService"/>.</summary>
    public SalonProfileService(
        ISalonRepository salonRepository,
        ISalonServiceRepository salonServiceRepository,
        IStaffRepository staffRepository,
        IPortfolioRepository portfolioRepository,
        IReviewRepository reviewRepository)
    {
        _salonRepository = salonRepository;
        _salonServiceRepository = salonServiceRepository;
        _staffRepository = staffRepository;
        _portfolioRepository = portfolioRepository;
        _reviewRepository = reviewRepository;
    }

    /// <summary>Returns all active salons, optionally filtered by search term.</summary>
    public async Task<List<SalonSummaryDto>> GetActiveSalonsAsync(
        string? search = null,
        CancellationToken cancellationToken = default)
    {
        var salons = await _salonRepository.GetAllAsync(includeArchived: false, cancellationToken);
        IEnumerable<Salon> query = salons;

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(s =>
                s.Name.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                s.Slug.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                s.Address.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                (s.Description != null && s.Description.Contains(term, StringComparison.OrdinalIgnoreCase)));
        }

        return query.Select(MapSummary).ToList();
    }

    /// <summary>Returns the full public salon page payload for an active salon by its URL slug.</summary>
    /// <exception cref="NotFoundException">Thrown when the salon does not exist or is archived.</exception>
    public async Task<SalonPageDto> GetSalonPageBySlugAsync(string slug, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(slug))
            throw new NotFoundException(nameof(Salon), slug ?? string.Empty);

        var salon = await _salonRepository.GetBySlugAsync(slug, cancellationToken);
        if (salon is null || !salon.IsActive)
            throw new NotFoundException(nameof(Salon), slug);

        return await BuildSalonPageAsync(salon, cancellationToken);
    }

    /// <summary>Returns the full public salon page payload for an active salon by its identifier.</summary>
    /// <exception cref="NotFoundException">Thrown when the salon does not exist or is archived.</exception>
    public async Task<SalonPageDto> GetSalonPageByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var salon = await _salonRepository.GetByIdAsync(id, cancellationToken);
        if (salon is null || !salon.IsActive)
            throw new NotFoundException(nameof(Salon), id);

        return await BuildSalonPageAsync(salon, cancellationToken);
    }

    /// <summary>Updates a salon's profile, media, and geographic coordinates.</summary>
    /// <exception cref="ValidationException">Thrown when request payload is null.</exception>
    /// <exception cref="NotFoundException">Thrown when the salon does not exist.</exception>
    public async Task<SalonPageDto> UpdateSalonProfileAsync(
        Guid id,
        UpdateSalonProfileRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request is null)
            throw new ValidationException("Request payload is required.");

        var salon = await _salonRepository.GetByIdAsync(id, cancellationToken)
            ?? throw new NotFoundException(nameof(Salon), id);

        salon.UpdateProfile(
            request.Name,
            request.PhoneNumber,
            request.Address,
            request.Description,
            request.LogoUrl,
            request.CoverImageUrl,
            request.ImageUrls,
            request.Latitude,
            request.Longitude);

        await _salonRepository.UpdateAsync(salon, cancellationToken);
        return await BuildSalonPageAsync(salon, cancellationToken);
    }

    private async Task<SalonPageDto> BuildSalonPageAsync(Salon salon, CancellationToken cancellationToken)
    {
        var allServices = await _salonServiceRepository.GetAllActiveAsync(cancellationToken);
        var allStaff = await _staffRepository.GetAllActiveAsync(cancellationToken);
        var allPortfolio = await _portfolioRepository.GetAllAsync(null, null, cancellationToken);
        var totalSalons = await _salonRepository.CountAsync(null, cancellationToken);

        // Single-salon deployments created prior to SalonId scoping store SalonId = null on legacy items.
        // Fall back to unassigned items only when no entity carries a SalonId and there is at most one salon.
        var anyScoped = allServices.Any(s => s.SalonId.HasValue)
            || allStaff.Any(st => st.SalonId.HasValue)
            || allPortfolio.Any(p => p.SalonId.HasValue);
        var includeUnassigned = !anyScoped && totalSalons <= 1;

        var salonServices = allServices
            .Where(s => s.SalonId == salon.Id || (includeUnassigned && s.SalonId == null))
            .ToList();

        var salonStaff = allStaff
            .Where(st => st.SalonId == salon.Id || (includeUnassigned && st.SalonId == null))
            .ToList();

        var salonPortfolio = allPortfolio
            .Where(p => p.IsPublished && (p.SalonId == salon.Id || (includeUnassigned && p.SalonId == null)))
            .ToList();

        var allReviews = await _reviewRepository.GetAllAsync(null, null, null, cancellationToken);
        var staffIds = salonStaff.Select(st => st.Id).ToHashSet();
        var serviceIds = salonServices.Select(s => s.Id).ToHashSet();

        var matchingReviews = allReviews
            .Where(r => string.Equals(r.Status, "published", StringComparison.OrdinalIgnoreCase))
            .Where(r => includeUnassigned
                || (r.StaffId.HasValue && staffIds.Contains(r.StaffId.Value))
                || (r.ServiceId.HasValue && serviceIds.Contains(r.ServiceId.Value)))
            .ToList();

        var ratingSummary = new SalonRatingSummaryDto(
            matchingReviews.Count == 0 ? 0.0 : Math.Round(matchingReviews.Average(r => r.Rating), 1),
            matchingReviews.Count);

        return new SalonPageDto(
            salon.Id,
            salon.Name,
            salon.Slug,
            salon.PhoneNumber,
            new SalonLocationDto(salon.Address, salon.Latitude, salon.Longitude),
            salon.Description,
            salon.LogoUrl,
            salon.CoverImageUrl,
            salon.ImageUrls.ToList(),
            salonServices.Select(s => SalonServiceManager.MapToDto(s, salonStaff)).ToList(),
            salonPortfolio.Select(PortfolioService.MapToDto).ToList(),
            salonStaff.Select(StaffService.MapToDto).ToList(),
            ratingSummary,
            salon.CreatedAt,
            salon.UpdatedAt);
    }

    private static SalonSummaryDto MapSummary(Salon s) => new(
        s.Id,
        s.Name,
        s.Slug,
        s.PhoneNumber,
        new SalonLocationDto(s.Address, s.Latitude, s.Longitude),
        s.Description,
        s.LogoUrl,
        s.CoverImageUrl,
        s.IsActive,
        s.CreatedAt);
}
