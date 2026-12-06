using BarberSalon.API.Common;
using BarberSalon.Application.Common.Exceptions;
using BarberSalon.Application.Salons.DTOs;
using BarberSalon.Application.Salons.Services;
using BarberSalon.Domain.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BarberSalon.API.Controllers;

/// <summary>
/// Exposes public salon profile pages (location, logo, gallery, services, portfolio, staff)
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

    /// <summary>Lists all active salons with optional search filtering.</summary>
    /// <param name="search">Optional search term matched against name, slug, address, or description.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>List of active salon summaries.</returns>
    [HttpGet]
    [AllowAnonymous]
    [ProducesResponseType(typeof(ApiResponse<List<SalonSummaryDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAll(
        [FromQuery] string? search = null,
        CancellationToken cancellationToken = default)
    {
        var salons = await _salonProfileService.GetActiveSalonsAsync(search, cancellationToken);
        return Ok(ApiResponse<List<SalonSummaryDto>>.CreateSuccess(salons, "Active salons retrieved successfully."));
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
            return Ok(ApiResponse<SalonPageDto>.CreateSuccess(page, "Salon profile retrieved successfully."));
        }
        catch (NotFoundException ex)
        {
            return NotFound(new ApiResponse<object?>(null, false, ex.Message));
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
            return Ok(ApiResponse<SalonPageDto>.CreateSuccess(page, "Salon profile retrieved successfully."));
        }
        catch (NotFoundException ex)
        {
            return NotFound(new ApiResponse<object?>(null, false, ex.Message));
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
            return Ok(ApiResponse<SalonPageDto>.CreateSuccess(updated, "Salon profile updated successfully."));
        }
        catch (NotFoundException ex)
        {
            return NotFound(new ApiResponse<object?>(null, false, ex.Message));
        }
        catch (ValidationException ex)
        {
            return BadRequest(new ApiResponse<object?>(null, false, ex.Message));
        }
        catch (DomainException ex)
        {
            return BadRequest(new ApiResponse<object?>(null, false, ex.Message));
        }
    }
}
