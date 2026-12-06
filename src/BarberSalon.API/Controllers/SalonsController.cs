using BarberSalon.API.Common;
using BarberSalon.Application.Common.Exceptions;
using BarberSalon.Application.Salons.DTOs;
using BarberSalon.Application.Salons.Services;
using BarberSalon.Domain.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BarberSalon.API.Controllers;

/// <summary>
/// Exposes public salon discovery (with filtering and pagination), full salon detail pages,
/// and administrative profile updates.
/// </summary>
[ApiController]
[Route("api/v1/salons")]
public sealed class SalonsController : ControllerBase
{
    private readonly SalonProfileService _salonProfileService;

    /// <summary>Initializes a new instance of <see cref="SalonsController"/>.</summary>
    /// <param name="salonProfileService">Application service for salon profiles.</param>
    public SalonsController(SalonProfileService salonProfileService)
    {
        _salonProfileService = salonProfileService;
    }

    /// <summary>Lists active salons with optional search, district, city, openNow filters, and pagination.</summary>
    /// <param name="search">Optional search term matched against name, subtitle, slug, address, city, district, or description.</param>
    /// <param name="district">Optional district filter (or "all" to include all districts).</param>
    /// <param name="city">Optional city filter (or "all" to include all cities).</param>
    /// <param name="openNow">When true, returns only salons currently open in Asia/Tehran time.</param>
    /// <param name="page">1-based page number (default 1).</param>
    /// <param name="pageSize">Page size between 1 and 100 (default 10).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Paginated list of active salon summaries.</returns>
    [HttpGet]
    [AllowAnonymous]
    [ProducesResponseType(typeof(ApiResponse<PagedSalonsResponseDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetAll(
        [FromQuery] string? search = null,
        [FromQuery] string? district = null,
        [FromQuery] string? city = null,
        [FromQuery] bool openNow = false,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var salons = await _salonProfileService.GetActiveSalonsAsync(
                search,
                district,
                city,
                openNow,
                page,
                pageSize,
                cancellationToken);

            return Ok(ApiResponse<PagedSalonsResponseDto>.CreateSuccess(
                salons,
                "فهرست سالن‌های فعال لومینوس با موفقیت دریافت شد."));
        }
        catch (ValidationException ex)
        {
            return BadRequest(ApiResponse<object>.CreateFailure(ex.Message, ex.Errors ?? [ex.Message]));
        }
    }

    /// <summary>Returns the full Google-Place-style profile page for an active salon by its URL slug.</summary>
    /// <param name="slug">Unique URL slug of the salon.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Aggregated salon page payload.</returns>
    [HttpGet("{slug}")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(ApiResponse<SalonPageDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetBySlug(
        string slug,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var page = await _salonProfileService.GetSalonPageBySlugAsync(slug, cancellationToken);
            return Ok(ApiResponse<SalonPageDto>.CreateSuccess(page, "اطلاعات سالن با موفقیت دریافت شد."));
        }
        catch (NotFoundException ex)
        {
            return NotFound(ApiResponse<object>.CreateFailure(ex.Message, [ex.Message]));
        }
    }

    /// <summary>Returns the full Google-Place-style profile page for an active salon by its identifier.</summary>
    /// <param name="id">Unique identifier of the salon.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Aggregated salon page payload.</returns>
    [HttpGet("{id:guid}")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(ApiResponse<SalonPageDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetById(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var page = await _salonProfileService.GetSalonPageByIdAsync(id, cancellationToken);
            return Ok(ApiResponse<SalonPageDto>.CreateSuccess(page, "اطلاعات سالن با موفقیت دریافت شد."));
        }
        catch (NotFoundException ex)
        {
            return NotFound(ApiResponse<object>.CreateFailure(ex.Message, [ex.Message]));
        }
    }

    /// <summary>Updates a salon's public profile, media URLs, and geographic coordinates.</summary>
    /// <param name="id">Unique identifier of the salon.</param>
    /// <param name="request">Updated salon profile details.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Updated aggregated salon page payload.</returns>
    [HttpPut("{id:guid}")]
    [Authorize(Policy = "AdminOnly")]
    [ProducesResponseType(typeof(ApiResponse<SalonPageDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdateProfile(
        Guid id,
        [FromBody] UpdateSalonProfileRequest request,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var updated = await _salonProfileService.UpdateSalonProfileAsync(id, request, cancellationToken);
            return Ok(ApiResponse<SalonPageDto>.CreateSuccess(updated, "اطلاعات سالن با موفقیت به‌روزرسانی شد."));
        }
        catch (NotFoundException ex)
        {
            return NotFound(ApiResponse<object>.CreateFailure(ex.Message, [ex.Message]));
        }
        catch (ValidationException ex)
        {
            return BadRequest(ApiResponse<object>.CreateFailure(ex.Message, ex.Errors ?? [ex.Message]));
        }
        catch (DomainException ex)
        {
            return BadRequest(ApiResponse<object>.CreateFailure(ex.Message, [ex.Message]));
        }
    }
}
