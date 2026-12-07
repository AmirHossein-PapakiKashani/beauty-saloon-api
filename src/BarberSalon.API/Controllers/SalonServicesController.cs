using BarberSalon.API.Common;
using BarberSalon.Application.Common.Exceptions;
using BarberSalon.Application.SalonServices.DTOs;
using BarberSalon.Application.SalonServices.Services;
using Microsoft.AspNetCore.Mvc;

namespace BarberSalon.API.Controllers;

/// <summary>
/// Manages salon services (e.g. Haircut, Beard Trim).
/// </summary>
[ApiController]
[Route("api/v1/salon-services")]
public sealed class SalonServicesController : ControllerBase
{
    private readonly SalonServiceManager _manager;

    /// <summary>Creates a new instance of <see cref="SalonServicesController"/>.</summary>
    /// <param name="manager">Application service for salon services.</param>
    public SalonServicesController(SalonServiceManager manager)
    {
        _manager = manager;
    }

    /// <summary>Returns salon services filtered by status or admin role.</summary>
    /// <remarks>Returns active services by default for public callers; returns all services for Admin/SuperAdmin or when status=all.</remarks>
    /// <param name="status">Optional filter by status ("active", "inactive", "all").</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A list of salon services wrapped in standard response envelope.</returns>
    [HttpGet]
    [ProducesResponseType(typeof(ApiResponse<List<SalonServiceDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAll(
        [FromQuery] string? status = null,
        CancellationToken cancellationToken = default)
    {
        var normalizedStatus = status?.Trim().ToLowerInvariant();
        var isAdmin = User.IsInRole("Admin") || User.IsInRole("SuperAdmin");

        if (normalizedStatus == "all" || (string.IsNullOrEmpty(normalizedStatus) && isAdmin))
        {
            var allServices = await _manager.GetAllAsync(cancellationToken);
            return Ok(ApiResponse<List<SalonServiceDto>>.CreateSuccess(allServices, "All salon services retrieved successfully."));
        }

        if (normalizedStatus is "inactive" or "archived")
        {
            var inactiveServices = await _manager.GetAllInactiveAsync(cancellationToken);
            return Ok(ApiResponse<List<SalonServiceDto>>.CreateSuccess(inactiveServices, "Inactive salon services retrieved successfully."));
        }

        var services = await _manager.GetAllActiveAsync(cancellationToken);
        return Ok(ApiResponse<List<SalonServiceDto>>.CreateSuccess(services, "Active salon services retrieved successfully."));
    }

    /// <summary>Returns a single salon service by its identifier.</summary>
    /// <param name="id">The unique identifier of the salon service.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The salon service details wrapped in standard response envelope.</returns>
    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(ApiResponse<SalonServiceDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken = default)
    {
        try
        {
            var service = await _manager.GetByIdAsync(id, cancellationToken);
            return Ok(ApiResponse<SalonServiceDto>.CreateSuccess(service, "Salon service retrieved successfully."));
        }
        catch (NotFoundException ex)
        {
            return NotFound(new ApiResponse<object?>(null, false, ex.Message));
        }
    }

    /// <summary>Creates and persists a new salon service.</summary>
    [HttpPost]
    [ProducesResponseType(typeof(ApiResponse<SalonServiceDto>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Create(
        [FromBody] CreateSalonServiceRequest request,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var created = await _manager.CreateAsync(request, cancellationToken);
            return StatusCode(StatusCodes.Status201Created, ApiResponse<SalonServiceDto>.CreateSuccess(created, "Salon service created successfully."));
        }
        catch (ValidationException ex)
        {
            return BadRequest(new ApiResponse<object?>(null, false, ex.Message));
        }
    }

    /// <summary>Updates an existing salon service.</summary>
    [HttpPut("{id:guid}")]
    [ProducesResponseType(typeof(ApiResponse<SalonServiceDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Update(
        Guid id,
        [FromBody] UpdateSalonServiceRequest request,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var updated = await _manager.UpdateAsync(id, request, cancellationToken);
            return Ok(ApiResponse<SalonServiceDto>.CreateSuccess(updated, "Salon service updated successfully."));
        }
        catch (NotFoundException ex)
        {
            return NotFound(new ApiResponse<object?>(null, false, ex.Message));
        }
        catch (ValidationException ex)
        {
            return BadRequest(new ApiResponse<object?>(null, false, ex.Message));
        }
    }

    /// <summary>Toggles or updates the active status of a salon service.</summary>
    [HttpPatch("{id:guid}/toggle-active")]
    [HttpPatch("{id:guid}/status")]
    [ProducesResponseType(typeof(ApiResponse<SalonServiceDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ToggleActive(
        Guid id,
        [FromBody] ToggleServiceStatusRequest? request = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var updated = await _manager.SetActiveStatusAsync(id, request?.IsActive, cancellationToken);
            return Ok(ApiResponse<SalonServiceDto>.CreateSuccess(updated, "Salon service status updated successfully."));
        }
        catch (NotFoundException ex)
        {
            return NotFound(new ApiResponse<object?>(null, false, ex.Message));
        }
    }

    /// <summary>Archives (soft deletes) a salon service.</summary>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await _manager.ArchiveAsync(id, cancellationToken);
            return Ok(ApiResponse<object?>.CreateSuccess(null, "Salon service archived successfully."));
        }
        catch (NotFoundException ex)
        {
            return NotFound(new ApiResponse<object?>(null, false, ex.Message));
        }
    }
}

public sealed record ToggleServiceStatusRequest(bool? IsActive = null);

