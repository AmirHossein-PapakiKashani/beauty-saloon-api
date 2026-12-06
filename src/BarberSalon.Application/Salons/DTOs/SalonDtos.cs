using BarberSalon.Application.Portfolio.DTOs;
using BarberSalon.Application.SalonServices.DTOs;
using BarberSalon.Application.Staff.DTOs;

namespace BarberSalon.Application.Salons.DTOs;

/// <summary>Geographic location and street address of a salon.</summary>
public sealed record SalonLocationDto(
    string Address,
    double? Latitude,
    double? Longitude);

/// <summary>Aggregated customer review summary for a salon.</summary>
public sealed record SalonRatingSummaryDto(
    double AverageRating,
    int TotalReviews);

/// <summary>Summary read model for listing active salons.</summary>
public sealed record SalonSummaryDto(
    Guid Id,
    string Name,
    string Slug,
    string PhoneNumber,
    SalonLocationDto Location,
    string? Description,
    string? LogoUrl,
    string? CoverImageUrl,
    bool IsActive,
    DateTime CreatedAt);

/// <summary>
/// Full Google-Place-style public profile for a salon page, aggregating
/// location, logo, cover/gallery images, description, active services,
/// published portfolio items, active staff, and rating summary.
/// </summary>
public sealed record SalonPageDto(
    Guid Id,
    string Name,
    string Slug,
    string PhoneNumber,
    SalonLocationDto Location,
    string? Description,
    string? LogoUrl,
    string? CoverImageUrl,
    List<string> ImageUrls,
    List<SalonServiceDto> Services,
    List<PortfolioItemDto> Portfolio,
    List<StaffDto> Staff,
    SalonRatingSummaryDto RatingSummary,
    DateTime CreatedAt,
    DateTime UpdatedAt);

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
    double? Longitude = null);
