using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using BarberSalon.Application.Salons.DTOs;
using BarberSalon.Domain.Salons.Entities;
using BarberSalon.Infrastructure.Persistence;
using BarberSalon.IntegrationTests.Helpers;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BarberSalon.IntegrationTests.Salons;

public class AdminSalonsControllerTests : IClassFixture<BarberSalonWebFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    private readonly BarberSalonWebFactory _factory;
    private readonly HttpClient _client;

    public AdminSalonsControllerTests(BarberSalonWebFactory factory)
    {
        _factory = factory;
        _client = factory.GetClient();
    }

    [Fact]
    public async Task GetAndUpdateSettings_RequiresAdmin_ValidatesWith422_AndPersistsChanges()
    {
        var slug = $"admin-salon-{Guid.NewGuid():N}"[..20];
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var salon = Salon.Create(
                "سالن زعفرانیه",
                slug,
                "۰۲۱-۲۲۰۱۸۸۹۰",
                "خیابان زعفرانیه، روبروی مرکز تجاری پالادیوم",
                DateTime.UtcNow,
                subtitle: "آتلیه سلطنتی",
                district: "zaferanieh",
                city: "تهران");
            db.Salons.Add(salon);
            await db.SaveChangesAsync();
        }

        // Unauthenticated -> 401
        var unauthGet = await _client.GetAsync($"/api/v1/admin/salons/{slug}/settings");
        unauthGet.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        // Staff role -> 403
        using var staffClient = _factory.GetClient();
        staffClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", $"mock_staff_{Guid.NewGuid()}");
        var staffGet = await staffClient.GetAsync($"/api/v1/admin/salons/{slug}/settings");
        staffGet.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // Admin GET -> 200
        using var adminClient = _factory.GetClient();
        adminClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "mock_admin_token");
        var adminGet = await adminClient.GetAsync($"/api/v1/admin/salons/{slug}/settings");
        adminGet.StatusCode.Should().Be(HttpStatusCode.OK);
        var getEnvelope = await adminGet.Content.ReadFromJsonAsync<ApiResponseEnvelope<AdminSalonSettingsDto>>(JsonOptions);
        getEnvelope!.Success.Should().BeTrue();
        getEnvelope.Data.Slug.Should().Be(slug);
        getEnvelope.Data.Location.City.Should().Be("تهران");

        // Invalid PUT -> 422 UnprocessableEntity with errors[]
        var invalidPayload = new UpdateAdminSalonSettingsRequest(
            Name: "اب",
            Subtitle: null,
            LogoUrl: "not-a-url",
            CoverImage: "",
            Description: null,
            Location: new UpdateAdminSalonLocationRequest("کوتاه", "", "bad-map-url", null),
            PhoneNumber: "123");

        var badPut = await adminClient.PutAsJsonAsync($"/api/v1/admin/salons/{slug}/settings", invalidPayload);
        badPut.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        var badEnvelope = await badPut.Content.ReadFromJsonAsync<ApiResponseEnvelope<object?>>(JsonOptions);
        badEnvelope!.Success.Should().BeFalse();
        badEnvelope.Errors.Should().NotBeNullOrEmpty();

        // Valid PUT -> 200 OK
        var validPayload = new UpdateAdminSalonSettingsRequest(
            Name: "سالن رویال زعفرانیه",
            Subtitle: "آتلیه پرچمدار سلطنتی",
            LogoUrl: "https://storage.luminous.ir/salons/logos/zaferanieh-logo.png",
            CoverImage: "https://storage.luminous.ir/salons/covers/zaferanieh-cover.jpg",
            Description: "توضیحات کامل سالن زعفرانیه",
            Location: new UpdateAdminSalonLocationRequest(
                "خیابان زعفرانیه، روبروی مرکز تجاری پالادیوم، طبقه ۳",
                "تهران",
                "https://neshan.org/maps/@35.807,51.417,16z",
                new SalonCoordinatesDto(35.807, 51.417)),
            PhoneNumber: "۰۲۱-۲۲۰۱۸۸۹۰");

        var okPut = await adminClient.PutAsJsonAsync($"/api/v1/admin/salons/{slug}/settings", validPayload);
        okPut.StatusCode.Should().Be(HttpStatusCode.OK);
        var okEnvelope = await okPut.Content.ReadFromJsonAsync<ApiResponseEnvelope<UpdateAdminSalonSettingsResultDto>>(JsonOptions);
        okEnvelope!.Success.Should().BeTrue();
        okEnvelope.Data.Slug.Should().Be(slug);

        // Verify persisted via public detail endpoint
        var publicGet = await _client.GetAsync($"/api/v1/salons/{slug}");
        publicGet.StatusCode.Should().Be(HttpStatusCode.OK);
        var publicPage = await publicGet.Content.ReadFromJsonAsync<ApiResponseEnvelope<SalonPageDto>>(JsonOptions);
        publicPage!.Data.Name.Should().Be("سالن رویال زعفرانیه");
        publicPage.Data.Location.MapUrl.Should().Be("https://neshan.org/maps/@35.807,51.417,16z");
    }

    [Fact]
    public async Task UploadSalonMedia_RequiresAdmin_ValidatesFileAndType_Returns201Created()
    {
        var slug = $"upload-salon-{Guid.NewGuid():N}"[..20];
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.Salons.Add(Salon.Create("Upload Salon", slug, "02122018890", "Tehran, Jordan St 10", DateTime.UtcNow));
            await db.SaveChangesAsync();
        }

        using var adminClient = _factory.GetClient();
        adminClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "mock_admin_token");

        using var form = new MultipartFormDataContent();
        var bytes = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
        var fileContent = new ByteArrayContent(bytes);
        fileContent.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        form.Add(fileContent, "file", "cover.png");
        form.Add(new StringContent("cover"), "type");

        var response = await adminClient.PostAsync($"/api/v1/admin/salons/{slug}/upload", form);
        response.StatusCode.Should().Be(HttpStatusCode.Created);

        var envelope = await response.Content.ReadFromJsonAsync<ApiResponseEnvelope<UploadSalonMediaResultDto>>(JsonOptions);
        envelope!.Success.Should().BeTrue();
        envelope.Data.Type.Should().Be("cover");
        envelope.Data.MimeType.Should().Be("image/png");
        envelope.Data.FileSize.Should().Be(bytes.Length);
        envelope.Data.Url.Should().Contain($"/uploads/salons/covers/cover-{slug}-");

        // Invalid type -> 400
        using var invalidTypeForm = new MultipartFormDataContent();
        var badFileContent = new ByteArrayContent(bytes);
        badFileContent.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        invalidTypeForm.Add(badFileContent, "file", "x.png");
        invalidTypeForm.Add(new StringContent("avatar"), "type");

        var badResp = await adminClient.PostAsync($"/api/v1/admin/salons/{slug}/upload", invalidTypeForm);
        badResp.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    private sealed record ApiResponseEnvelope<T>(T Data, bool Success, string Message, IReadOnlyList<string>? Errors = null);
}
