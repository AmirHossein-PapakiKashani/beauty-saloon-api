using BarberSalon.Application.Portfolio.DTOs;
using BarberSalon.Application.SalonServices.DTOs;
using BarberSalon.Application.Staff.DTOs;

namespace BarberSalon.Application.Salons.DTOs;

/// <summary>Geographic coordinates of a salon.</summary>
public sealed record SalonCoordinatesDto(
    double Lat,
    double Lng);

/// <summary>Geographic location, city, street address, and map link of a salon.</summary>
public sealed record SalonLocationDto(
    string Address,
    string City,
    string? MapUrl,
    SalonCoordinatesDto? Coordinates);

/// <summary>Human-readable weekly operating hours summary for a salon.</summary>
public sealed record SalonWeeklyHoursDto(
    string Weekdays,
    string Thursdays,
    string Fridays);

/// <summary>Summary of an active stylist/staff member working at a salon.</summary>
public sealed record SalonResidentStaffDto(
    Guid Id,
    string Slug,
    string Name,
    string Title,
    string? AvatarUrl,
    double Rating,
    int ExperienceYears,
    string NextSlot);

/// <summary>Aggregated customer review summary for a salon.</summary>
public sealed record SalonRatingSummaryDto(
    double AverageRating,
    int TotalReviews);

/// <summary>Summary read model for listing active salons.</summary>
public sealed record SalonSummaryDto(
    Guid Id,
    string Name,
    string? Subtitle,
    string Slug,
    string? District,
    string City,
    string Address,
    SalonLocationDto Location,
    string PhoneNumber,
    string? CoverImage,
    string? LogoUrl,
    string? Description,
    string? Badge,
    double Rating,
    int ReviewCount,
    bool IsOpen,
    string OpenHoursText,
    string NextAvailableSlot,
    bool IsActive,
    DateTime CreatedAt);

/// <summary>Paginated response payload for active salons listing.</summary>
public sealed record PagedSalonsResponseDto(
    List<SalonSummaryDto> Items,
    int TotalCount,
    int Page,
    int PageSize,
    int TotalPages);

/// <summary>
/// Full Google-Place-style public profile for a salon page, aggregating
/// location, logo, cover/gallery images, description, active services,
/// published portfolio items, active staff, weekly hours, and rating summary.
/// </summary>
public sealed record SalonPageDto(
    Guid Id,
    string Name,
    string? Subtitle,
    string Slug,
    string? District,
    string City,
    string Address,
    SalonLocationDto Location,
    string PhoneNumber,
    string? CoverImage,
    string? LogoUrl,
    string? Description,
    string? Badge,
    double Rating,
    int ReviewCount,
    bool IsOpen,
    string OpenHoursText,
    string NextAvailableSlot,
    List<string> GalleryImages,
    List<SalonResidentStaffDto> ResidentStaff,
    SalonWeeklyHoursDto WeeklyHours,
    List<SalonServiceDto> Services,
    List<PortfolioItemDto> Portfolio,
    List<StaffDto> Staff,
    SalonRatingSummaryDto RatingSummary,
    bool IsActive,
    DateTime CreatedAt,
    DateTime UpdatedAt);

/// <summary>Admin settings read model for a salon.</summary>
public sealed record AdminSalonSettingsDto(
    string Slug,
    string Name,
    string? Subtitle,
    string? LogoUrl,
    string? CoverImage,
    string? Description,
    SalonLocationDto Location,
    string PhoneNumber,
    string? Badge,
    string? District,
    SalonWeeklyHoursDto WeeklyHours);

/// <summary>Location input for updating admin salon settings.</summary>
public sealed record UpdateAdminSalonLocationRequest(
    string Address,
    string City,
    string? MapUrl = null,
    SalonCoordinatesDto? Coordinates = null);

/// <summary>Input payload for updating a salon's settings from the admin panel.</summary>
public sealed record UpdateAdminSalonSettingsRequest(
    string Name,
    string? Subtitle,
    string LogoUrl,
    string CoverImage,
    string? Description,
    UpdateAdminSalonLocationRequest Location,
    string? PhoneNumber = null,
    string? District = null,
    string? Badge = null);

/// <summary>Result payload returned after updating admin salon settings.</summary>
public sealed record UpdateAdminSalonSettingsResultDto(
    string Slug,
    DateTime UpdatedAt);

/// <summary>Result payload returned after uploading a salon logo or cover image.</summary>
public sealed record UploadSalonMediaResultDto(
    string Url,
    string Type,
    long FileSize,
    string MimeType);

/// <summary>Input payload for updating a salon's public profile.</summary>
public sealed record UpdateSalonProfileRequest(
    string Name,
    string PhoneNumber,
    string Address,
    string? Description = null,
    string? LogoUrl = null,
    string? CoverImageUrl = null,
    List<string>? ImageUrls = null,
    double? Latitude = null,
    double? Longitude = null,
    string? Subtitle = null,
    string? District = null,
    string? City = null,
    string? MapUrl = null,
    string? Badge = null);
