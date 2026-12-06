using BarberSalon.Domain.Common;

namespace BarberSalon.Domain.Salons.Entities;

/// <summary>
/// Represents a beauty salon branch with profile, media, and geographic location details.
/// </summary>
public sealed class Salon : BaseEntity
{
    private const int MaxGalleryImages = 20;
    private const int MaxUrlLength = 500;
    private const int MaxDescriptionLength = 2000;
    private const int MaxSubtitleLength = 80;
    private const int MaxShortLabelLength = 100;
    private const string DefaultCity = "تهران";

    /// <summary>Display name of the salon.</summary>
    public string Name { get; private set; } = default!;

    /// <summary>Optional ceremonial subtitle or tagline (e.g. "آتلیه سلطنتی").</summary>
    public string? Subtitle { get; private set; }

    /// <summary>Unique URL-friendly slug identifier for the salon.</summary>
    public string Slug { get; private set; } = default!;

    /// <summary>Optional district code (e.g. "zaferanieh", "niavaran").</summary>
    public string? District { get; private set; }

    /// <summary>City where the salon is located.</summary>
    public string City { get; private set; } = DefaultCity;

    /// <summary>Primary contact phone number.</summary>
    public string PhoneNumber { get; private set; } = default!;

    /// <summary>Full street address of the salon.</summary>
    public string Address { get; private set; } = default!;

    /// <summary>Optional public description shown on the salon's profile page.</summary>
    public string? Description { get; private set; }

    /// <summary>Optional user identifier of the salon owner.</summary>
    public Guid? OwnerUserId { get; private set; }

    /// <summary>Whether the salon is active and publicly visible.</summary>
    public bool IsActive { get; private set; }

    /// <summary>Optional logo image URL for the salon.</summary>
    public string? LogoUrl { get; private set; }

    /// <summary>Optional main cover image URL for the salon.</summary>
    public string? CoverImageUrl { get; private set; }

    /// <summary>Optional map navigation URL (Google Maps, Neshan, Balad).</summary>
    public string? MapUrl { get; private set; }

    /// <summary>Optional highlight badge (e.g. "آتلیه پرچمدار (Flagship)").</summary>
    public string? Badge { get; private set; }

    /// <summary>Cached or baseline rating (0 to 5).</summary>
    public double Rating { get; private set; }

    /// <summary>Cached or baseline review count.</summary>
    public int ReviewCount { get; private set; }

    private List<string>? _imageUrls;
    /// <summary>Gallery image URLs showcasing the salon.</summary>
    public List<string> ImageUrls
    {
        get => _imageUrls ??= new();
        private set => _imageUrls = value ?? new();
    }

    /// <summary>Optional geographic latitude (-90 to 90).</summary>
    public double? Latitude { get; private set; }

    /// <summary>Optional geographic longitude (-180 to 180).</summary>
    public double? Longitude { get; private set; }

    private Salon() : base() { }

    private Salon(
        string name,
        string slug,
        string phoneNumber,
        string address,
        DateTime createdAt,
        Guid? ownerUserId,
        string? description,
        string? logoUrl,
        string? coverImageUrl,
        List<string> imageUrls,
        double? latitude,
        double? longitude,
        string? subtitle,
        string? district,
        string city,
        string? mapUrl,
        string? badge,
        double rating,
        int reviewCount)
        : base(createdAt)
    {
        Name = name.Trim();
        Slug = slug.Trim().ToLowerInvariant();
        PhoneNumber = phoneNumber.Trim();
        Address = address.Trim();
        OwnerUserId = ownerUserId;
        Description = NormalizeOptionalText(description);
        LogoUrl = NormalizeOptionalText(logoUrl);
        CoverImageUrl = NormalizeOptionalText(coverImageUrl);
        ImageUrls = imageUrls;
        Latitude = latitude;
        Longitude = longitude;
        Subtitle = NormalizeOptionalText(subtitle);
        District = NormalizeDistrict(district);
        City = string.IsNullOrWhiteSpace(city) ? DefaultCity : city.Trim();
        MapUrl = NormalizeOptionalText(mapUrl);
        Badge = NormalizeOptionalText(badge);
        Rating = rating;
        ReviewCount = reviewCount;
        IsActive = true;
    }

    /// <summary>Creates a new active <see cref="Salon"/> instance with validation.</summary>
    public static Salon Create(
        string name,
        string slug,
        string phoneNumber,
        string address,
        DateTime createdAt,
        Guid? ownerUserId = null,
        string? description = null,
        string? logoUrl = null,
        string? coverImageUrl = null,
        List<string>? imageUrls = null,
        double? latitude = null,
        double? longitude = null,
        string? subtitle = null,
        string? district = null,
        string? city = null,
        string? mapUrl = null,
        string? badge = null,
        double rating = 0,
        int reviewCount = 0)
    {
        var effectiveCity = string.IsNullOrWhiteSpace(city) ? DefaultCity : city.Trim();
        ValidateCore(name, slug, phoneNumber, address, description);
        ValidateMediaAndLocation(logoUrl, coverImageUrl, imageUrls, latitude, longitude, mapUrl, out var normalizedImages);
        ValidateMetadata(subtitle, district, effectiveCity, badge, rating, reviewCount);

        return new Salon(
            name,
            slug,
            phoneNumber,
            address,
            createdAt,
            ownerUserId,
            description,
            logoUrl,
            coverImageUrl,
            normalizedImages,
            latitude,
            longitude,
            subtitle,
            district,
            effectiveCity,
            mapUrl,
            badge,
            rating,
            reviewCount);
    }

    /// <summary>Updates basic contact details while preserving media and location fields.</summary>
    public void UpdateDetails(string name, string phoneNumber, string address, string? description)
    {
        ValidateCore(name, Slug, phoneNumber, address, description);
        Name = name.Trim();
        PhoneNumber = phoneNumber.Trim();
        Address = address.Trim();
        Description = NormalizeOptionalText(description);
        Touch();
    }

    /// <summary>Updates the salon's full public profile including media and geographic location.</summary>
    public void UpdateProfile(
        string name,
        string phoneNumber,
        string address,
        string? description,
        string? logoUrl,
        string? coverImageUrl,
        List<string>? imageUrls,
        double? latitude,
        double? longitude,
        string? subtitle = null,
        string? district = null,
        string? city = null,
        string? mapUrl = null,
        string? badge = null)
    {
        var effectiveCity = string.IsNullOrWhiteSpace(city) ? City : city.Trim();
        ValidateCore(name, Slug, phoneNumber, address, description);
        ValidateMediaAndLocation(logoUrl, coverImageUrl, imageUrls, latitude, longitude, mapUrl, out var normalizedImages);
        ValidateMetadata(subtitle ?? Subtitle, district ?? District, effectiveCity, badge ?? Badge, Rating, ReviewCount);

        Name = name.Trim();
        PhoneNumber = phoneNumber.Trim();
        Address = address.Trim();
        Description = NormalizeOptionalText(description);
        LogoUrl = NormalizeOptionalText(logoUrl);
        CoverImageUrl = NormalizeOptionalText(coverImageUrl);
        ImageUrls = normalizedImages;
        Latitude = latitude;
        Longitude = longitude;
        if (subtitle is not null) Subtitle = NormalizeOptionalText(subtitle);
        if (district is not null) District = NormalizeDistrict(district);
        City = effectiveCity;
        if (mapUrl is not null) MapUrl = NormalizeOptionalText(mapUrl);
        if (badge is not null) Badge = NormalizeOptionalText(badge);
        Touch();
    }

    /// <summary>Updates salon identity, media, and location from the admin salon settings endpoint.</summary>
    public void UpdateAdminSettings(
        string name,
        string? subtitle,
        string logoUrl,
        string coverImageUrl,
        string? description,
        string address,
        string city,
        string? mapUrl,
        double? latitude,
        double? longitude,
        string? phoneNumber,
        string? district = null,
        string? badge = null)
    {
        var effectivePhone = string.IsNullOrWhiteSpace(phoneNumber) ? PhoneNumber : phoneNumber.Trim();
        var effectiveCity = string.IsNullOrWhiteSpace(city) ? DefaultCity : city.Trim();
        ValidateCore(name, Slug, effectivePhone, address, description);
        ValidateMediaAndLocation(logoUrl, coverImageUrl, ImageUrls, latitude, longitude, mapUrl, out _);
        ValidateMetadata(subtitle, district ?? District, effectiveCity, badge ?? Badge, Rating, ReviewCount);

        Name = name.Trim();
        Subtitle = NormalizeOptionalText(subtitle);
        LogoUrl = logoUrl.Trim();
        CoverImageUrl = coverImageUrl.Trim();
        Description = NormalizeOptionalText(description);
        Address = address.Trim();
        City = effectiveCity;
        MapUrl = NormalizeOptionalText(mapUrl);
        Latitude = latitude;
        Longitude = longitude;
        PhoneNumber = effectivePhone;
        if (district is not null) District = NormalizeDistrict(district);
        if (badge is not null) Badge = NormalizeOptionalText(badge);
        Touch();
    }

    /// <summary>Assigns an owner user to the salon.</summary>
    public void AssignOwner(Guid ownerUserId)
    {
        OwnerUserId = ownerUserId;
        Touch();
    }

    /// <summary>Archives the salon, hiding it from public listings.</summary>
    public void Archive()
    {
        if (!IsActive)
        {
            throw new DomainException("This salon is already archived.");
        }

        IsActive = false;
        Touch();
    }

    /// <summary>Reactivates an archived salon.</summary>
    public void Activate()
    {
        IsActive = true;
        Touch();
    }

    private static string? NormalizeOptionalText(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string? NormalizeDistrict(string? district)
        => string.IsNullOrWhiteSpace(district) ? null : district.Trim().ToLowerInvariant();

    private static void ValidateCore(
        string name,
        string slug,
        string phoneNumber,
        string address,
        string? description)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new DomainException("Salon name is required.");
        if (name.Trim().Length > 100)
            throw new DomainException("Salon name cannot exceed 100 characters.");
        if (string.IsNullOrWhiteSpace(slug))
            throw new DomainException("Salon slug is required.");
        if (slug.Trim().Length > 100)
            throw new DomainException("Salon slug cannot exceed 100 characters.");
        if (string.IsNullOrWhiteSpace(phoneNumber))
            throw new DomainException("Salon phone number is required.");
        if (phoneNumber.Trim().Length > 20)
            throw new DomainException("Salon phone number cannot exceed 20 characters.");
        if (string.IsNullOrWhiteSpace(address))
            throw new DomainException("Salon address is required.");
        if (address.Trim().Length > 300)
            throw new DomainException("Salon address cannot exceed 300 characters.");
        if (description is not null && description.Trim().Length > MaxDescriptionLength)
            throw new DomainException($"Salon description cannot exceed {MaxDescriptionLength} characters.");
    }

    private static void ValidateMediaAndLocation(
        string? logoUrl,
        string? coverImageUrl,
        List<string>? imageUrls,
        double? latitude,
        double? longitude,
        string? mapUrl,
        out List<string> normalizedImages)
    {
        if (!string.IsNullOrWhiteSpace(logoUrl) && logoUrl.Trim().Length > MaxUrlLength)
            throw new DomainException($"Logo URL cannot exceed {MaxUrlLength} characters.");

        if (!string.IsNullOrWhiteSpace(coverImageUrl) && coverImageUrl.Trim().Length > MaxUrlLength)
            throw new DomainException($"Cover image URL cannot exceed {MaxUrlLength} characters.");

        if (!string.IsNullOrWhiteSpace(mapUrl))
        {
            var trimmedMap = mapUrl.Trim();
            if (trimmedMap.Length > MaxUrlLength)
                throw new DomainException($"Map URL cannot exceed {MaxUrlLength} characters.");
            if (!Uri.TryCreate(trimmedMap, UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
                throw new DomainException("Map URL must be a valid HTTP or HTTPS URL.");
        }

        normalizedImages = (imageUrls ?? new List<string>())
            .Where(u => !string.IsNullOrWhiteSpace(u))
            .Select(u => u.Trim())
            .ToList();

        if (normalizedImages.Count > MaxGalleryImages)
            throw new DomainException($"Salon cannot have more than {MaxGalleryImages} gallery images.");

        if (normalizedImages.Any(u => u.Length > MaxUrlLength))
            throw new DomainException($"Gallery image URL cannot exceed {MaxUrlLength} characters.");

        if (latitude.HasValue != longitude.HasValue)
            throw new DomainException("Both latitude and longitude must be provided together.");

        if (latitude.HasValue && (double.IsNaN(latitude.Value) || double.IsInfinity(latitude.Value) || latitude.Value < -90 || latitude.Value > 90))
            throw new DomainException("Latitude must be between -90 and 90.");

        if (longitude.HasValue && (double.IsNaN(longitude.Value) || double.IsInfinity(longitude.Value) || longitude.Value < -180 || longitude.Value > 180))
            throw new DomainException("Longitude must be between -180 and 180.");
    }

    private static void ValidateMetadata(
        string? subtitle,
        string? district,
        string city,
        string? badge,
        double rating,
        int reviewCount)
    {
        if (!string.IsNullOrWhiteSpace(subtitle) && subtitle.Trim().Length > MaxSubtitleLength)
            throw new DomainException($"Salon subtitle cannot exceed {MaxSubtitleLength} characters.");

        if (!string.IsNullOrWhiteSpace(district) && district.Trim().Length > MaxShortLabelLength)
            throw new DomainException($"Salon district cannot exceed {MaxShortLabelLength} characters.");

        if (city.Length > MaxShortLabelLength)
            throw new DomainException($"Salon city cannot exceed {MaxShortLabelLength} characters.");

        if (!string.IsNullOrWhiteSpace(badge) && badge.Trim().Length > MaxShortLabelLength)
            throw new DomainException($"Salon badge cannot exceed {MaxShortLabelLength} characters.");

        if (double.IsNaN(rating) || double.IsInfinity(rating) || rating < 0 || rating > 5)
            throw new DomainException("Salon rating must be between 0 and 5.");

        if (reviewCount < 0)
            throw new DomainException("Salon review count cannot be negative.");
    }
}
