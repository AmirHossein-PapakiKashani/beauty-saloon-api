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

    /// <summary>Display name of the salon.</summary>
    public string Name { get; private set; } = default!;

    /// <summary>Unique URL-friendly slug identifier for the salon.</summary>
    public string Slug { get; private set; } = default!;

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
        double? longitude)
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
        double? longitude = null)
    {
        ValidateCore(name, slug, phoneNumber, address, description);
        ValidateMediaAndLocation(logoUrl, coverImageUrl, imageUrls, latitude, longitude, out var normalizedImages);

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
            longitude);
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
        double? longitude)
    {
        ValidateCore(name, Slug, phoneNumber, address, description);
        ValidateMediaAndLocation(logoUrl, coverImageUrl, imageUrls, latitude, longitude, out var normalizedImages);

        Name = name.Trim();
        PhoneNumber = phoneNumber.Trim();
        Address = address.Trim();
        Description = NormalizeOptionalText(description);
        LogoUrl = NormalizeOptionalText(logoUrl);
        CoverImageUrl = NormalizeOptionalText(coverImageUrl);
        ImageUrls = normalizedImages;
        Latitude = latitude;
        Longitude = longitude;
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
        out List<string> normalizedImages)
    {
        if (!string.IsNullOrWhiteSpace(logoUrl) && logoUrl.Trim().Length > MaxUrlLength)
            throw new DomainException($"Logo URL cannot exceed {MaxUrlLength} characters.");

        if (!string.IsNullOrWhiteSpace(coverImageUrl) && coverImageUrl.Trim().Length > MaxUrlLength)
            throw new DomainException($"Cover image URL cannot exceed {MaxUrlLength} characters.");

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
}
