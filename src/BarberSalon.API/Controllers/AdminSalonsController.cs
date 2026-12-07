using System.Text.RegularExpressions;
using BarberSalon.API.Common;
using BarberSalon.Application.Common.Exceptions;
using BarberSalon.Application.Salons.DTOs;
using BarberSalon.Application.Salons.Services;
using BarberSalon.Domain.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BarberSalon.API.Controllers;

/// <summary>
/// Admin endpoints for viewing and updating salon identity, location settings, and logo/cover media.
/// </summary>
[ApiController]
[Route("api/v1/admin/salons")]
[Authorize(Policy = "AdminOnly")]
public sealed partial class AdminSalonsController : ControllerBase
{
    private static readonly Dictionary<string, string> AllowedMimeToExt = new(StringComparer.OrdinalIgnoreCase)
    {
        ["image/jpeg"] = ".jpg",
        ["image/png"] = ".png",
        ["image/webp"] = ".webp"
    };

    private const long MaxFileSizeBytes = 5 * 1024 * 1024; // 5 MB

    private readonly SalonProfileService _salonProfileService;
    private readonly IWebHostEnvironment _env;
    private readonly IConfiguration _configuration;

    /// <summary>Initializes a new instance of <see cref="AdminSalonsController"/>.</summary>
    public AdminSalonsController(
        SalonProfileService salonProfileService,
        IWebHostEnvironment env,
        IConfiguration configuration)
    {
        _salonProfileService = salonProfileService;
        _env = env;
        _configuration = configuration;
    }

    /// <summary>Gets current identity, media, and location settings for a salon by slug.</summary>
    /// <param name="slug">Unique URL slug of the salon.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    [HttpGet("{slug}/settings")]
    [ProducesResponseType(typeof(ApiResponse<AdminSalonSettingsDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetSettings(
        string slug,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var settings = await _salonProfileService.GetAdminSalonSettingsAsync(slug, cancellationToken);
            return Ok(ApiResponse<AdminSalonSettingsDto>.CreateSuccess(
                settings,
                "تنظیمات سالن با موفقیت دریافت شد."));
        }
        catch (NotFoundException ex)
        {
            return NotFound(ApiResponse<object>.CreateFailure(ex.Message, [ex.Message]));
        }
    }

    /// <summary>Updates identity, media URLs, and location settings for a salon by slug.</summary>
    /// <param name="slug">Unique URL slug of the salon.</param>
    /// <param name="request">Updated salon settings payload.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    [HttpPut("{slug}/settings")]
    [ProducesResponseType(typeof(ApiResponse<UpdateAdminSalonSettingsResultDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> UpdateSettings(
        string slug,
        [FromBody] UpdateAdminSalonSettingsRequest request,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var result = await _salonProfileService.UpdateAdminSalonSettingsAsync(slug, request, cancellationToken);
            return Ok(ApiResponse<UpdateAdminSalonSettingsResultDto>.CreateSuccess(
                result,
                "تنظیمات سالن با موفقیت به‌روزرسانی شد."));
        }
        catch (NotFoundException ex)
        {
            return NotFound(ApiResponse<object>.CreateFailure(ex.Message, [ex.Message]));
        }
        catch (ValidationException ex)
        {
            return UnprocessableEntity(ApiResponse<object>.CreateFailure(ex.Message, ex.Errors ?? [ex.Message]));
        }
        catch (DomainException ex)
        {
            return BadRequest(ApiResponse<object>.CreateFailure(ex.Message, [ex.Message]));
        }
    }

    /// <summary>Uploads a logo or cover image file directly for a salon.</summary>
    /// <param name="slug">Unique URL slug of the salon.</param>
    /// <param name="file">Binary image file (JPEG, PNG, WebP, max 5 MB).</param>
    /// <param name="type">Media type: "logo" or "cover".</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    [HttpPost("{slug}/upload")]
    [RequestSizeLimit(6 * 1024 * 1024)]
    [ProducesResponseType(typeof(ApiResponse<UploadSalonMediaResultDto>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status413PayloadTooLarge)]
    public async Task<IActionResult> UploadMedia(
        string slug,
        IFormFile? file,
        [FromForm] string? type,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var salon = await _salonProfileService.EnsureSalonExistsBySlugAsync(slug, cancellationToken);

            var normalizedType = type?.Trim().ToLowerInvariant();
            if (normalizedType is not ("logo" or "cover"))
            {
                return BadRequest(ApiResponse<object>.CreateFailure(
                    "نوع فایل باید 'logo' یا 'cover' باشد.",
                    ["نوع فایل نامعتبر است."]));
            }

            if (file is null || file.Length == 0)
            {
                return BadRequest(ApiResponse<object>.CreateFailure(
                    "فایلی ارسال نشده است.",
                    ["فایل تصویر الزامی است."]));
            }

            if (!AllowedMimeToExt.TryGetValue(file.ContentType, out var ext))
            {
                return BadRequest(ApiResponse<object>.CreateFailure(
                    $"نوع فایل '{file.ContentType}' مجاز نیست. تنها JPEG, PNG, WebP قابل قبول است.",
                    ["فرمت فایل تصویر مجاز نیست."]));
            }

            if (file.Length > MaxFileSizeBytes)
            {
                return StatusCode(
                    StatusCodes.Status413PayloadTooLarge,
                    ApiResponse<object>.CreateFailure(
                        "حجم فایل نباید بیش از ۵ مگابایت باشد.",
                        ["حجم فایل بیش از ۵ مگابایت است."]));
            }

            var safeSlug = SafeSlugRegex().Replace(salon.Slug, "-").Trim('-');
            if (string.IsNullOrEmpty(safeSlug))
                safeSlug = "salon";

            var folder = normalizedType == "logo" ? "logos" : "covers";
            var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var fileName = $"{normalizedType}-{safeSlug}-{timestamp}-{Guid.NewGuid():N}"[..Math.Min(80, $"{normalizedType}-{safeSlug}-{timestamp}-{Guid.NewGuid():N}".Length)] + ext;

            var webRoot = _env.WebRootPath ?? Path.Combine(_env.ContentRootPath, "wwwroot");
            var uploadDir = Path.Combine(webRoot, "uploads", "salons", folder);
            Directory.CreateDirectory(uploadDir);

            var filePath = Path.Combine(uploadDir, fileName);
            await using (var stream = new FileStream(filePath, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                await file.CopyToAsync(stream, cancellationToken);
            }

            var configuredBaseUrl = _configuration["AppBaseUrl"]?.TrimEnd('/');
            var baseUrl = !string.IsNullOrWhiteSpace(configuredBaseUrl)
                ? configuredBaseUrl
                : Request?.Host.HasValue == true
                    ? $"{Request.Scheme}://{Request.Host}{Request.PathBase}".TrimEnd('/')
                    : "http://localhost:5019";
            var publicUrl = $"{baseUrl}/uploads/salons/{folder}/{fileName}";

            var result = new UploadSalonMediaResultDto(
                publicUrl,
                normalizedType,
                file.Length,
                file.ContentType);

            return StatusCode(
                StatusCodes.Status201Created,
                ApiResponse<UploadSalonMediaResultDto>.CreateSuccess(
                    result,
                    "تصویر با موفقیت در فضای ابری ذخیره شد."));
        }
        catch (NotFoundException ex)
        {
            return NotFound(ApiResponse<object>.CreateFailure(ex.Message, [ex.Message]));
        }
    }

    [GeneratedRegex("[^a-z0-9-]")]
    private static partial Regex SafeSlugRegex();
}
