using BarberSalon.Application.Common.Interfaces;
using BarberSalon.Application.Portfolio.DTOs;
using BarberSalon.Application.Portfolio.Interfaces;
using BarberSalon.Domain.Portfolio.Entities;

namespace BarberSalon.Application.Portfolio.Services;

public sealed class PortfolioService(
    IPortfolioRepository portfolioRepository,
    IUnitOfWork unitOfWork)
{
    public async Task<List<PortfolioItemDto>> GetAllAsync(string? category = null, Guid? staffId = null, CancellationToken ct = default)
    {
        var items = await portfolioRepository.GetAllAsync(category, staffId, ct);
        return items.Select(MapToDto).ToList();
    }

    public async Task<PortfolioItemDto?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        var item = await portfolioRepository.GetByIdAsync(id, ct);
        return item is null ? null : MapToDto(item);
    }

    public async Task<PortfolioItemDto> CreateAsync(CreatePortfolioItemRequest req, CancellationToken ct = default)
    {
        var item = PortfolioItem.Create(
            req.Title,
            req.Category,
            req.BeforeImageUrl,
            req.AfterImageUrl,
            req.Description,
            req.StaffId);

        if (req.SalonId.HasValue)
        {
            item.AssignToSalon(req.SalonId.Value);
        }

        await portfolioRepository.AddAsync(item, ct);
        await unitOfWork.SaveChangesAsync(ct);

        return MapToDto(item);
    }

    public async Task<PortfolioItemDto?> UpdateAsync(Guid id, UpdatePortfolioItemRequest req, CancellationToken ct = default)
    {
        var item = await portfolioRepository.GetByIdAsync(id, ct);
        if (item is null) return null;

        item.Update(req.Title, req.Category, req.BeforeImageUrl, req.AfterImageUrl, req.Description, req.StaffId);
        if (req.SalonId.HasValue)
        {
            item.AssignToSalon(req.SalonId.Value);
        }
        await unitOfWork.SaveChangesAsync(ct);
        return MapToDto(item);
    }

    public async Task<bool> DeleteAsync(Guid id, CancellationToken ct = default)
    {
        var item = await portfolioRepository.GetByIdAsync(id, ct);
        if (item is null) return false;

        portfolioRepository.Remove(item);
        await unitOfWork.SaveChangesAsync(ct);
        return true;
    }

    public async Task<PortfolioItemDto?> LikeAsync(Guid id, CancellationToken ct = default)
    {
        var item = await portfolioRepository.GetByIdAsync(id, ct);
        if (item is null) return null;

        item.IncrementLikes();
        await unitOfWork.SaveChangesAsync(ct);
        return MapToDto(item);
    }

    public async Task<PortfolioItemDto?> ToggleFeaturedAsync(Guid id, CancellationToken ct = default)
    {
        var item = await portfolioRepository.GetByIdAsync(id, ct);
        if (item is null) return null;

        item.ToggleFeatured();
        await unitOfWork.SaveChangesAsync(ct);
        return MapToDto(item);
    }

    public async Task<PortfolioItemDto?> TogglePublishedAsync(Guid id, CancellationToken ct = default)
    {
        var item = await portfolioRepository.GetByIdAsync(id, ct);
        if (item is null) return null;

        item.TogglePublished();
        await unitOfWork.SaveChangesAsync(ct);
        return MapToDto(item);
    }

    internal static PortfolioItemDto MapToDto(PortfolioItem p) =>
        new(p.Id, p.Title, p.Category, p.BeforeImageUrl, p.AfterImageUrl, p.Description, p.StaffId, p.CreatedAt, p.LikesCount, p.IsFeatured, p.IsPublished, p.SalonId);
}
