using BarberSalon.Domain.Common;

namespace BarberSalon.Domain.Portfolio.Entities;

public sealed class PortfolioItem : BaseEntity
{
    private PortfolioItem() { }

    public string Title { get; private set; } = string.Empty;
    public string Category { get; private set; } = string.Empty;
    public string BeforeImageUrl { get; private set; } = string.Empty;
    public string AfterImageUrl { get; private set; } = string.Empty;
    public string? Description { get; private set; }
    public Guid? StaffId { get; private set; }
    public Guid? SalonId { get; private set; }
    public int LikesCount { get; private set; }
    public bool IsFeatured { get; private set; }
    public bool IsPublished { get; private set; } = true;

    public void IncrementLikes()
    {
        LikesCount++;
        Touch();
    }

    public void ToggleFeatured()
    {
        IsFeatured = !IsFeatured;
        Touch();
    }

    public void TogglePublished()
    {
        IsPublished = !IsPublished;
        Touch();
    }

    /// <summary>Associates this portfolio item with a specific salon.</summary>
    /// <exception cref="DomainException">Thrown when <paramref name="salonId"/> is <see cref="Guid.Empty"/>.</exception>
    public void AssignToSalon(Guid? salonId)
    {
        if (salonId == Guid.Empty)
            throw new DomainException("Salon identifier cannot be empty.");

        SalonId = salonId;
        Touch();
    }

    public static PortfolioItem Create(
        string title,
        string category,
        string beforeImageUrl,
        string afterImageUrl,
        string? description = null,
        Guid? staffId = null)
    {
        Validate(title, category, beforeImageUrl, afterImageUrl);

        return new PortfolioItem
        {
            Title = title.Trim(),
            Category = category.Trim(),
            BeforeImageUrl = beforeImageUrl.Trim(),
            AfterImageUrl = afterImageUrl.Trim(),
            Description = description?.Trim(),
            StaffId = staffId
        };
    }

    public void Update(
        string title,
        string category,
        string beforeImageUrl,
        string afterImageUrl,
        string? description = null,
        Guid? staffId = null)
    {
        Validate(title, category, beforeImageUrl, afterImageUrl);

        Title = title.Trim();
        Category = category.Trim();
        BeforeImageUrl = beforeImageUrl.Trim();
        AfterImageUrl = afterImageUrl.Trim();
        Description = description?.Trim();
        StaffId = staffId;
        Touch();
    }

    private static void Validate(string title, string category, string beforeImageUrl, string afterImageUrl)
    {
        if (string.IsNullOrWhiteSpace(title))
            throw new DomainException("Portfolio item title is required.");
        if (string.IsNullOrWhiteSpace(category))
            throw new DomainException("Portfolio item category is required.");
        if (string.IsNullOrWhiteSpace(beforeImageUrl))
            throw new DomainException("Before image URL is required.");
        if (string.IsNullOrWhiteSpace(afterImageUrl))
            throw new DomainException("After image URL is required.");
    }
}

