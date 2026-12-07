using BarberSalon.API.Common;
using Microsoft.AspNetCore.Mvc;

namespace BarberSalon.API.Controllers;

/// <summary>Handles physical file uploads for portfolio images and salon media.</summary>
[ApiController]
[Route("api/v1/upload")]
public sealed class UploadController(
    IWebHostEnvironment env,
    IConfiguration configuration,
    ILogger<UploadController> logger) : ControllerBase
{
    private static readonly Dictionary<string, string> MimeToExt = new(StringComparer.OrdinalIgnoreCase)
    {
        ["image/jpeg"] = ".jpg",
        ["image/jpg"] = ".jpg",
        ["image/pjpeg"] = ".jpg",
        ["image/png"] = ".png",
        ["image/x-png"] = ".png",
        ["image/webp"] = ".webp",
        ["image/gif"] = ".gif"
    };

    private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".webp", ".gif"
    };

    private const long MaxFileSizeBytes = 5 * 1024 * 1024; // 5 MB

    [HttpPost]
    [RequestSizeLimit(6 * 1024 * 1024)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status413PayloadTooLarge)]
    public async Task<IActionResult> Upload(IFormFile? file, CancellationToken cancellationToken = default)
    {
        var uploadedFile = file ?? (Request.HasFormContentType ? Request.Form.Files.FirstOrDefault() : null);
        if (uploadedFile is null || uploadedFile.Length == 0)
        {
            return BadRequest(new ApiResponse<object?>(null, false, "فایلی ارسال نشده است."));
        }

        var ext = ResolveExtension(uploadedFile);
        if (ext is null)
        {
            return BadRequest(new ApiResponse<object?>(null, false,
                $"نوع فایل '{uploadedFile.ContentType}' مجاز نیست. تنها JPEG, PNG, WebP, GIF قابل قبول است."));
        }

        if (uploadedFile.Length > MaxFileSizeBytes)
        {
            return StatusCode(StatusCodes.Status413PayloadTooLarge,
                new ApiResponse<object?>(null, false, "حجم فایل نباید بیش از ۵ مگابایت باشد."));
        }

        var monthFolder = DateTime.UtcNow.ToString("yyyy-MM");
        var fileName = $"{Guid.NewGuid()}{ext}";

        var webRoot = env.WebRootPath ?? Path.Combine(env.ContentRootPath, "wwwroot");
        var uploadDir = Path.Combine(webRoot, "uploads", monthFolder);
        Directory.CreateDirectory(uploadDir);

        var filePath = Path.Combine(uploadDir, fileName);

        await using (var stream = new FileStream(filePath, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            await uploadedFile.CopyToAsync(stream, cancellationToken);
        }

        var baseUrl = ResolvePublicBaseUrl();
        var publicUrl = $"{baseUrl}/uploads/{monthFolder}/{fileName}";

        logger.LogInformation("File uploaded: {FilePath}, public URL: {Url}", filePath, publicUrl);

        return Ok(ApiResponse<object>.CreateSuccess(new { url = publicUrl }, "فایل با موفقیت آپلود شد."));
    }

    private static string? ResolveExtension(IFormFile file)
    {
        if (!string.IsNullOrWhiteSpace(file.ContentType) &&
            MimeToExt.TryGetValue(file.ContentType.Trim(), out var matchedExt))
        {
            return matchedExt;
        }

        var isGenericContentType = string.IsNullOrWhiteSpace(file.ContentType) ||
            string.Equals(file.ContentType.Trim(), "application/octet-stream", StringComparison.OrdinalIgnoreCase);

        if (isGenericContentType)
        {
            var ext = Path.GetExtension(file.FileName);
            if (!string.IsNullOrWhiteSpace(ext) && AllowedExtensions.Contains(ext))
            {
                return ext.Equals(".jpeg", StringComparison.OrdinalIgnoreCase) ? ".jpg" : ext.ToLowerInvariant();
            }
        }

        return null;
    }

    private string ResolvePublicBaseUrl()
    {
        var configured = configuration["AppBaseUrl"]?.TrimEnd('/');
        if (!string.IsNullOrWhiteSpace(configured))
        {
            return configured;
        }

        if (Request?.Host.HasValue == true)
        {
            return $"{Request.Scheme}://{Request.Host}{Request.PathBase}".TrimEnd('/');
        }

        return "http://localhost:5019";
    }
}
