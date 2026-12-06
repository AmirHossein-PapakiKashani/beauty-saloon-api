using BarberSalon.Application.Booking.Interfaces;
using BarberSalon.Application.Booking.Services;
using BarberSalon.Application.Common.Exceptions;
using BarberSalon.Application.Common.Interfaces;
using BarberSalon.Application.Portfolio.Interfaces;
using BarberSalon.Application.Portfolio.Services;
using BarberSalon.Application.Reviews.Interfaces;
using BarberSalon.Application.SalonServices.Interfaces;
using BarberSalon.Application.SalonServices.Services;
using BarberSalon.Application.Salons.DTOs;
using BarberSalon.Application.Salons.Interfaces;
using BarberSalon.Application.Staff.Interfaces;
using BarberSalon.Application.Staff.Services;
using BarberSalon.Domain.Booking.Entities;
using BarberSalon.Domain.Portfolio.Entities;
using BarberSalon.Domain.Reviews.Entities;
using BarberSalon.Domain.SalonServices.Entities;
using BarberSalon.Domain.Salons.Entities;
using BarberSalon.Domain.Salons.Repositories;
using BarberSalon.Domain.Staff.Entities;

namespace BarberSalon.Application.Salons.Services;

/// <summary>
/// Application service providing public salon discovery, full salon profile aggregation,
/// and admin salon settings management.
/// </summary>
public sealed class SalonProfileService
{
    private static readonly TimeSpan CacheTtl = TimeSpan.FromMinutes(5);
    private const string ActiveSalonsCacheKey = "salons:active:all";

    private readonly ISalonRepository _salonRepository;
    private readonly ISalonServiceRepository _salonServiceRepository;
    private readonly IStaffRepository _staffRepository;
    private readonly IPortfolioRepository _portfolioRepository;
    private readonly IReviewRepository _reviewRepository;
    private readonly ISalonHourRepository? _salonHourRepository;
    private readonly IAppointmentRepository? _appointmentRepository;
    private readonly IClock? _clock;
    private readonly ISalonCache? _salonCache;

    /// <summary>Initializes a new instance of <see cref="SalonProfileService"/>.</summary>
    public SalonProfileService(
        ISalonRepository salonRepository,
        ISalonServiceRepository salonServiceRepository,
        IStaffRepository staffRepository,
        IPortfolioRepository portfolioRepository,
        IReviewRepository reviewRepository,
        ISalonHourRepository? salonHourRepository = null,
        IAppointmentRepository? appointmentRepository = null,
        IClock? clock = null,
        ISalonCache? salonCache = null)
    {
        _salonRepository = salonRepository;
        _salonServiceRepository = salonServiceRepository;
        _staffRepository = staffRepository;
        _portfolioRepository = portfolioRepository;
        _reviewRepository = reviewRepository;
        _salonHourRepository = salonHourRepository;
        _appointmentRepository = appointmentRepository;
        _clock = clock;
        _salonCache = salonCache;
    }

    /// <summary>Returns a paginated, filtered list of active salons with real-time open status.</summary>
    public async Task<PagedSalonsResponseDto> GetActiveSalonsAsync(
        string? search = null,
        string? district = null,
        string? city = null,
        bool openNow = false,
        int page = 1,
        int pageSize = 10,
        CancellationToken cancellationToken = default)
    {
        if (page < 1)
            throw new ValidationException("Page must be at least 1.");
        if (pageSize is < 1 or > 100)
            throw new ValidationException("PageSize must be between 1 and 100.");

        var salons = await GetCachedActiveSalonsAsync(cancellationToken);
        IEnumerable<Salon> query = salons;

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(s =>
                s.Name.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                (s.Subtitle != null && s.Subtitle.Contains(term, StringComparison.OrdinalIgnoreCase)) ||
                s.Slug.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                s.Address.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                s.City.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                (s.District != null && s.District.Contains(term, StringComparison.OrdinalIgnoreCase)) ||
                (s.Description != null && s.Description.Contains(term, StringComparison.OrdinalIgnoreCase)));
        }

        if (!string.IsNullOrWhiteSpace(district) && !district.Trim().Equals("all", StringComparison.OrdinalIgnoreCase))
        {
            var normalizedDistrict = district.Trim();
            query = query.Where(s => string.Equals(s.District, normalizedDistrict, StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrWhiteSpace(city) && !city.Trim().Equals("all", StringComparison.OrdinalIgnoreCase))
        {
            var normalizedCity = city.Trim();
            query = query.Where(s => string.Equals(s.City, normalizedCity, StringComparison.OrdinalIgnoreCase));
        }

        var filteredSalons = query.ToList();
        var utcNow = _clock?.UtcNow ?? DateTime.UtcNow;

        var salonIds = filteredSalons.Select(s => s.Id).ToList();
        var allHours = _salonHourRepository is null
            ? Array.Empty<SalonHour>()
            : await _salonHourRepository.GetBySalonIdsAsync(salonIds, cancellationToken) ?? Array.Empty<SalonHour>();
        var hoursLookup = allHours.ToLookup(h => h.SalonId);

        var statusBySalon = filteredSalons.ToDictionary(
            s => s.Id,
            s => SalonScheduleCalculator.ComputeOpenStatus(hoursLookup[s.Id].ToList(), utcNow));

        if (openNow)
        {
            filteredSalons = filteredSalons
                .Where(s => statusBySalon[s.Id].IsOpen)
                .ToList();
        }

        var totalCount = filteredSalons.Count;
        var totalPages = totalCount == 0 ? 0 : (int)Math.Ceiling(totalCount / (double)pageSize);
        var pagedSalons = filteredSalons
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToList();

        if (pagedSalons.Count == 0)
        {
            return new PagedSalonsResponseDto(new List<SalonSummaryDto>(), totalCount, page, pageSize, totalPages);
        }

        var allStaff = await _staffRepository.GetAllActiveAsync(cancellationToken) ?? new List<StaffMember>();
        var allServices = await _salonServiceRepository.GetAllActiveAsync(cancellationToken) ?? new List<SalonService>();
        var allReviews = await _reviewRepository.GetAllAsync(null, null, null, cancellationToken) ?? new List<Review>();
        var totalSalons = salons.Count;
        var includeUnassigned = IsSingleLegacySalon(allServices, allStaff, totalSalons);

        var todayDate = DateOnly.FromDateTime(SalonTime.FromUtc(utcNow));
        var todayAppointments = _appointmentRepository is null
            ? new List<Appointment>()
            : await _appointmentRepository.GetByDateAsync(todayDate, cancellationToken) ?? new List<Appointment>();

        var items = new List<SalonSummaryDto>(pagedSalons.Count);
        foreach (var salon in pagedSalons)
        {
            var salonStaff = FilterSalonStaff(allStaff, salon.Id, includeUnassigned);
            var salonServices = FilterSalonServices(allServices, salon.Id, includeUnassigned);
            var (avgRating, reviewCount) = ComputeRating(salon, salonStaff, salonServices, allReviews, includeUnassigned);
            var (isOpen, openHoursText) = statusBySalon[salon.Id];
            var nextSlot = SalonScheduleCalculator.ComputeNextAvailableSlot(salonStaff, todayAppointments, utcNow);

            items.Add(new SalonSummaryDto(
                salon.Id,
                salon.Name,
                salon.Subtitle,
                salon.Slug,
                salon.District,
                salon.City,
                salon.Address,
                MapLocation(salon),
                salon.PhoneNumber,
                salon.CoverImageUrl,
                salon.LogoUrl,
                salon.Description,
                salon.Badge,
                avgRating,
                reviewCount,
                isOpen,
                openHoursText,
                nextSlot,
                salon.IsActive,
                salon.CreatedAt));
        }

        return new PagedSalonsResponseDto(items, totalCount, page, pageSize, totalPages);
    }

    /// <summary>Returns the full public salon page payload for an active salon by its URL slug.</summary>
    /// <exception cref="NotFoundException">Thrown when the salon does not exist or is archived.</exception>
    public async Task<SalonPageDto> GetSalonPageBySlugAsync(string slug, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(slug))
            throw new NotFoundException(nameof(Salon), slug ?? string.Empty);

        var normalizedSlug = slug.Trim().ToLowerInvariant();
        var cacheKey = $"salons:detail:slug:{normalizedSlug}";
        var salon = _salonCache?.Get<Salon>(cacheKey);
        if (salon is null)
        {
            salon = await _salonRepository.GetBySlugAsync(normalizedSlug, cancellationToken);
            if (salon is not null && salon.IsActive)
            {
                _salonCache?.Set(cacheKey, salon, CacheTtl);
            }
        }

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
            request.Longitude,
            request.Subtitle,
            request.District,
            request.City,
            request.MapUrl,
            request.Badge);

        await _salonRepository.UpdateAsync(salon, cancellationToken);
        _salonCache?.InvalidateAll();
        return await BuildSalonPageAsync(salon, cancellationToken);
    }

    /// <summary>Returns the current admin settings for a salon identified by slug.</summary>
    /// <exception cref="NotFoundException">Thrown when no salon exists with the given slug.</exception>
    public async Task<AdminSalonSettingsDto> GetAdminSalonSettingsAsync(
        string slug,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(slug))
            throw new NotFoundException(nameof(Salon), slug ?? string.Empty);

        var salon = await _salonRepository.GetBySlugAsync(slug, cancellationToken)
            ?? throw new NotFoundException(nameof(Salon), slug);

        var hours = _salonHourRepository is null
            ? Array.Empty<SalonHour>()
            : await _salonHourRepository.GetBySalonIdAsync(salon.Id, cancellationToken);

        return new AdminSalonSettingsDto(
            salon.Slug,
            salon.Name,
            salon.Subtitle,
            salon.LogoUrl,
            salon.CoverImageUrl,
            salon.Description,
            MapLocation(salon),
            salon.PhoneNumber,
            salon.Badge,
            salon.District,
            SalonScheduleCalculator.BuildWeeklyHours(hours));
    }

    /// <summary>Validates and updates a salon's identity, media, and location settings from the admin panel.</summary>
    /// <exception cref="NotFoundException">Thrown when no salon exists with the given slug.</exception>
    /// <exception cref="ValidationException">Thrown with structured errors when any spec rule is violated.</exception>
    public async Task<UpdateAdminSalonSettingsResultDto> UpdateAdminSalonSettingsAsync(
        string slug,
        UpdateAdminSalonSettingsRequest request,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(slug))
            throw new NotFoundException(nameof(Salon), slug ?? string.Empty);

        var salon = await _salonRepository.GetBySlugAsync(slug, cancellationToken)
            ?? throw new NotFoundException(nameof(Salon), slug);

        var errors = ValidateAdminSettingsRequest(request);
        if (errors.Count > 0)
        {
            throw new ValidationException("داده‌های ارسالی برای ویرایش سالن نامعتبر است.", errors);
        }

        salon.UpdateAdminSettings(
            request!.Name,
            request.Subtitle,
            request.LogoUrl,
            request.CoverImage,
            request.Description,
            request.Location.Address,
            request.Location.City,
            request.Location.MapUrl,
            request.Location.Coordinates?.Lat,
            request.Location.Coordinates?.Lng,
            request.PhoneNumber,
            request.District,
            request.Badge);

        await _salonRepository.UpdateAsync(salon, cancellationToken);
        _salonCache?.InvalidateAll();

        return new UpdateAdminSalonSettingsResultDto(salon.Slug, salon.UpdatedAt);
    }

    /// <summary>Verifies that a salon exists by slug (used before media upload).</summary>
    /// <exception cref="NotFoundException">Thrown when the salon does not exist.</exception>
    public async Task<Salon> EnsureSalonExistsBySlugAsync(string slug, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(slug))
            throw new NotFoundException(nameof(Salon), slug ?? string.Empty);

        return await _salonRepository.GetBySlugAsync(slug, cancellationToken)
            ?? throw new NotFoundException(nameof(Salon), slug);
    }

    private async Task<IReadOnlyList<Salon>> GetCachedActiveSalonsAsync(CancellationToken cancellationToken)
    {
        var cached = _salonCache?.Get<List<Salon>>(ActiveSalonsCacheKey);
        if (cached is not null)
            return cached;

        var salons = (await _salonRepository.GetAllAsync(includeArchived: false, cancellationToken)).ToList();
        _salonCache?.Set(ActiveSalonsCacheKey, salons, CacheTtl);
        return salons;
    }

    private async Task<SalonPageDto> BuildSalonPageAsync(Salon salon, CancellationToken cancellationToken)
    {
        var allServices = await _salonServiceRepository.GetAllActiveAsync(cancellationToken) ?? new List<SalonService>();
        var allStaff = await _staffRepository.GetAllActiveAsync(cancellationToken) ?? new List<StaffMember>();
        var allPortfolio = await _portfolioRepository.GetAllAsync(null, null, cancellationToken) ?? new List<PortfolioItem>();
        var totalSalons = await _salonRepository.CountAsync(null, cancellationToken);
        var hours = _salonHourRepository is null
            ? Array.Empty<SalonHour>()
            : await _salonHourRepository.GetBySalonIdAsync(salon.Id, cancellationToken) ?? Array.Empty<SalonHour>();

        var anyScoped = allServices.Any(s => s.SalonId.HasValue)
            || allStaff.Any(st => st.SalonId.HasValue)
            || allPortfolio.Any(p => p.SalonId.HasValue);
        var includeUnassigned = !anyScoped && totalSalons <= 1;

        var salonServices = FilterSalonServices(allServices, salon.Id, includeUnassigned);
        var salonStaff = FilterSalonStaff(allStaff, salon.Id, includeUnassigned);
        var salonPortfolio = allPortfolio
            .Where(p => p.IsPublished && (p.SalonId == salon.Id || (includeUnassigned && p.SalonId == null)))
            .ToList();

        var allReviews = await _reviewRepository.GetAllAsync(null, null, null, cancellationToken) ?? new List<Review>();
        var (avgRating, reviewCount) = ComputeRating(salon, salonStaff, salonServices, allReviews, includeUnassigned);

        var utcNow = _clock?.UtcNow ?? DateTime.UtcNow;
        var (isOpen, openHoursText) = SalonScheduleCalculator.ComputeOpenStatus(hours, utcNow);
        var weeklyHours = SalonScheduleCalculator.BuildWeeklyHours(hours);
        var todayDate = DateOnly.FromDateTime(SalonTime.FromUtc(utcNow));
        var todayAppointments = _appointmentRepository is null
            ? new List<Appointment>()
            : await _appointmentRepository.GetByDateAsync(todayDate, cancellationToken) ?? new List<Appointment>();

        var nextAvailableSlot = SalonScheduleCalculator.ComputeNextAvailableSlot(salonStaff, todayAppointments, utcNow);

        var publishedReviews = allReviews
            .Where(r => string.Equals(r.Status, "published", StringComparison.OrdinalIgnoreCase))
            .ToList();

        var residentStaff = salonStaff.Select(st =>
        {
            var staffReviews = publishedReviews.Where(r => r.StaffId == st.Id).ToList();
            var staffRating = staffReviews.Count == 0
                ? avgRating
                : Math.Round(staffReviews.Average(r => r.Rating), 1);

            return new SalonResidentStaffDto(
                st.Id,
                st.Slug,
                st.FullName,
                st.Role,
                st.AvatarUrl,
                staffRating,
                st.YearsExperience,
                SalonScheduleCalculator.ComputeNextSlotForStaff(st.Id, todayAppointments, utcNow));
        }).ToList();

        var ratingSummary = new SalonRatingSummaryDto(avgRating, reviewCount);

        return new SalonPageDto(
            salon.Id,
            salon.Name,
            salon.Subtitle,
            salon.Slug,
            salon.District,
            salon.City,
            salon.Address,
            MapLocation(salon),
            salon.PhoneNumber,
            salon.CoverImageUrl,
            salon.LogoUrl,
            salon.Description,
            salon.Badge,
            avgRating,
            reviewCount,
            isOpen,
            openHoursText,
            nextAvailableSlot,
            salon.ImageUrls.ToList(),
            residentStaff,
            weeklyHours,
            salonServices.Select(s => SalonServiceManager.MapToDto(s, salonStaff)).ToList(),
            salonPortfolio.Select(PortfolioService.MapToDto).ToList(),
            salonStaff.Select(StaffService.MapToDto).ToList(),
            ratingSummary,
            salon.IsActive,
            salon.CreatedAt,
            salon.UpdatedAt);
    }

    private static List<string> ValidateAdminSettingsRequest(UpdateAdminSalonSettingsRequest? request)
    {
        var errors = new List<string>();
        if (request is null)
        {
            errors.Add("بدنه درخواست نمی‌تواند خالی باشد.");
            return errors;
        }

        var trimmedName = request.Name?.Trim() ?? string.Empty;
        if (trimmedName.Length < 3 || trimmedName.Length > 100)
            errors.Add("فیلد نام سالن (name) باید بین ۳ تا ۱۰۰ کاراکتر باشد.");

        if (!string.IsNullOrWhiteSpace(request.Subtitle) && request.Subtitle.Trim().Length > 80)
            errors.Add("عنوان تشریفاتی (subtitle) نباید بیش از ۸۰ کاراکتر باشد.");

        if (!SalonScheduleCalculator.IsValidHttpUrl(request.LogoUrl) || request.LogoUrl.Trim().Length > 500)
            errors.Add("فیلد لوگو (logoUrl) باید یک آدرس معتبر اینترنتی باشد.");

        if (!SalonScheduleCalculator.IsValidHttpUrl(request.CoverImage) || request.CoverImage.Trim().Length > 500)
            errors.Add("فیلد تصویر کاور (coverImage) باید یک آدرس معتبر اینترنتی باشد.");

        if (!string.IsNullOrWhiteSpace(request.Description) && request.Description.Trim().Length > 1500)
            errors.Add("توضیحات سالن (description) نباید بیش از ۱۵۰۰ کاراکتر باشد.");

        if (request.Location is null)
        {
            errors.Add("اطلاعات موقعیت مکانی (location) الزامی است.");
        }
        else
        {
            var trimmedAddress = request.Location.Address?.Trim() ?? string.Empty;
            if (trimmedAddress.Length < 10 || trimmedAddress.Length > 300)
                errors.Add("آدرس سالن (location.address) باید حداقل ۱۰ و حداکثر ۳۰۰ کاراکتر باشد.");

            var trimmedCity = request.Location.City?.Trim() ?? string.Empty;
            if (trimmedCity.Length == 0 || trimmedCity.Length > 100)
                errors.Add("نام شهر (location.city) الزامی است.");

            if (!string.IsNullOrWhiteSpace(request.Location.MapUrl) &&
                (!SalonScheduleCalculator.IsValidHttpUrl(request.Location.MapUrl) || request.Location.MapUrl.Trim().Length > 500))
            {
                errors.Add("فرمت لینک نقشه (location.mapUrl) باید یک آدرس معتبر اینترنتی باشد.");
            }

            if (request.Location.Coordinates is { } coords)
            {
                if (double.IsNaN(coords.Lat) || double.IsInfinity(coords.Lat) || coords.Lat < -90 || coords.Lat > 90)
                    errors.Add("عرض جغرافیایی (location.coordinates.lat) باید بین -90 تا 90 باشد.");

                if (double.IsNaN(coords.Lng) || double.IsInfinity(coords.Lng) || coords.Lng < -180 || coords.Lng > 180)
                    errors.Add("طول جغرافیایی (location.coordinates.lng) باید بین -180 تا 180 باشد.");
            }
        }

        if (!string.IsNullOrWhiteSpace(request.PhoneNumber) && !SalonScheduleCalculator.IsValidIranianPhone(request.PhoneNumber))
        {
            errors.Add("فرمت شماره تماس (phoneNumber) معتبر نیست.");
        }

        return errors;
    }

    private static bool IsSingleLegacySalon(
        IReadOnlyList<SalonService> allServices,
        IReadOnlyList<StaffMember> allStaff,
        int totalSalons)
    {
        var anyScoped = allServices.Any(s => s.SalonId.HasValue) || allStaff.Any(st => st.SalonId.HasValue);
        return !anyScoped && totalSalons <= 1;
    }

    private static List<SalonService> FilterSalonServices(
        IReadOnlyList<SalonService> allServices,
        Guid salonId,
        bool includeUnassigned) =>
        allServices.Where(s => s.SalonId == salonId || (includeUnassigned && s.SalonId == null)).ToList();

    private static List<StaffMember> FilterSalonStaff(
        IReadOnlyList<StaffMember> allStaff,
        Guid salonId,
        bool includeUnassigned) =>
        allStaff.Where(st => st.SalonId == salonId || (includeUnassigned && st.SalonId == null)).ToList();

    private static (double AverageRating, int ReviewCount) ComputeRating(
        Salon salon,
        List<StaffMember> salonStaff,
        List<SalonService> salonServices,
        IReadOnlyList<Review> allReviews,
        bool includeUnassigned)
    {
        var staffIds = salonStaff.Select(st => st.Id).ToHashSet();
        var serviceIds = salonServices.Select(s => s.Id).ToHashSet();

        var matchingReviews = allReviews
            .Where(r => string.Equals(r.Status, "published", StringComparison.OrdinalIgnoreCase))
            .Where(r => includeUnassigned
                || (r.StaffId.HasValue && staffIds.Contains(r.StaffId.Value))
                || (r.ServiceId.HasValue && serviceIds.Contains(r.ServiceId.Value)))
            .ToList();

        if (matchingReviews.Count > 0)
        {
            return (Math.Round(matchingReviews.Average(r => r.Rating), 1), matchingReviews.Count);
        }

        return (salon.Rating, salon.ReviewCount);
    }

    private static SalonLocationDto MapLocation(Salon salon) => new(
        salon.Address,
        salon.City,
        salon.MapUrl,
        salon.Latitude.HasValue && salon.Longitude.HasValue
            ? new SalonCoordinatesDto(salon.Latitude.Value, salon.Longitude.Value)
            : null);
}
