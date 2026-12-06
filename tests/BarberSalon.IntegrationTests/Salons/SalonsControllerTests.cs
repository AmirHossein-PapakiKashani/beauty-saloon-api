using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using BarberSalon.Application.Salons.DTOs;
using BarberSalon.Domain.Portfolio.Entities;
using BarberSalon.Domain.Reviews.Entities;
using BarberSalon.Domain.SalonServices.Entities;
using BarberSalon.Domain.Salons.Entities;
using BarberSalon.Domain.Staff.Entities;
using BarberSalon.Infrastructure.Persistence;
using BarberSalon.IntegrationTests.Helpers;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BarberSalon.IntegrationTests.Salons;

public class SalonsControllerTests : IClassFixture<BarberSalonWebFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    private readonly BarberSalonWebFactory _factory;
    private readonly HttpClient _client;

    public SalonsControllerTests(BarberSalonWebFactory factory)
    {
        _factory = factory;
        _client = factory.GetClient();
    }

    [Fact]
    public async Task GetAll_ReturnsActiveSalonsOnly_AndSupportsSearch()
    {
        var activeSlug = $"luminous-{Guid.NewGuid():N}"[..20];
        var archivedSlug = $"archived-{Guid.NewGuid():N}"[..20];

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var active = Salon.Create(
                "Luminous Jordan",
                activeSlug,
                "02188881111",
                "Tehran, Jordan Blvd",
                DateTime.UtcNow,
                description: "Main branch",
                logoUrl: "https://cdn.example.com/logo.png",
                coverImageUrl: "https://cdn.example.com/cover.jpg",
                latitude: 35.7575,
                longitude: 51.4100);
            var archived = Salon.Create(
                "Archived Branch",
                archivedSlug,
                "02188882222",
                "Tehran, Old St",
                DateTime.UtcNow);
            archived.Archive();

            db.Salons.AddRange(active, archived);
            await db.SaveChangesAsync();
        }

        var response = await _client.GetAsync($"/api/v1/salons?search={activeSlug}&page=1&pageSize=10");
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var envelope = await response.Content.ReadFromJsonAsync<ApiResponseEnvelope<PagedSalonsResponseDto>>(JsonOptions);
        envelope.Should().NotBeNull();
        envelope!.Success.Should().BeTrue();
        envelope.Data.TotalCount.Should().Be(1);
        envelope.Data.Page.Should().Be(1);
        envelope.Data.PageSize.Should().Be(10);
        envelope.Data.Items.Should().ContainSingle(s => s.Slug == activeSlug);
        envelope.Data.Items.Should().NotContain(s => s.Slug == archivedSlug);
    }

    [Fact]
    public async Task GetAll_SupportsDistrictCityAndPagination()
    {
        var token = Guid.NewGuid().ToString("N")[..8];
        var s1Slug = $"zaf-{token}";
        var s2Slug = $"nia-{token}";

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.Salons.AddRange(
                Salon.Create("سالن زعفرانیه تست", s1Slug, "02122018890", "تهران، زعفرانیه، پالادیوم", DateTime.UtcNow,
                    district: $"zaf-{token}", city: "تهران"),
                Salon.Create("سالن نیاوران تست", s2Slug, "02122804412", "تهران، باهنر، پلاک ۷۲", DateTime.UtcNow,
                    district: $"nia-{token}", city: "تهران"));
            await db.SaveChangesAsync();
        }

        var filteredResp = await _client.GetAsync($"/api/v1/salons?district=zaf-{token}&city=تهران&page=1&pageSize=5");
        filteredResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var filtered = await filteredResp.Content.ReadFromJsonAsync<ApiResponseEnvelope<PagedSalonsResponseDto>>(JsonOptions);
        filtered!.Data.TotalCount.Should().Be(1);
        filtered.Data.Items.Should().ContainSingle(s => s.Slug == s1Slug);

        var pagedResp = await _client.GetAsync($"/api/v1/salons?search={token}&page=2&pageSize=1");
        pagedResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var paged = await pagedResp.Content.ReadFromJsonAsync<ApiResponseEnvelope<PagedSalonsResponseDto>>(JsonOptions);
        paged!.Data.TotalCount.Should().Be(2);
        paged.Data.TotalPages.Should().Be(2);
        paged.Data.Items.Should().HaveCount(1);
    }

    [Fact]
    public async Task GetBySlug_WhenActiveSalonExists_ReturnsFullGooglePlaceStylePage()
    {
        var slug = $"studio-{Guid.NewGuid():N}"[..20];
        Guid salonId;
        Guid serviceId;
        Guid staffId;
        Guid portfolioId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            var salon = Salon.Create(
                "Studio Royal",
                slug,
                "02191002030",
                "Tehran, Elahieh, St 5",
                DateTime.UtcNow,
                description: "Full-service beauty & grooming salon",
                logoUrl: "https://cdn.example.com/royal-logo.png",
                coverImageUrl: "https://cdn.example.com/royal-cover.jpg",
                imageUrls: new List<string> { "https://cdn.example.com/r1.jpg", "https://cdn.example.com/r2.jpg" },
                latitude: 35.7921,
                longitude: 51.4285);
            salonId = salon.Id;

            var service = SalonService.Create($"Royal Cut {slug}", "Luxury haircut", 45, 250_000m, "haircut");
            service.AssignToSalon(salonId);
            serviceId = service.Id;

            var staff = StaffMember.Create(
                "Reza Stylist",
                $"reza-{slug}",
                "09123334455",
                "10 years experience",
                "Senior Stylist",
                10,
                serviceIds: new List<Guid> { serviceId },
                servicePrices: new Dictionary<Guid, decimal> { [serviceId] = 300_000m });
            staff.AssignToSalon(salonId);
            staffId = staff.Id;

            var portfolio = PortfolioItem.Create(
                "Modern Taper",
                "haircut",
                "https://cdn.example.com/b.jpg",
                "https://cdn.example.com/a.jpg",
                "Precision taper",
                staffId);
            portfolio.AssignToSalon(salonId);
            portfolioId = portfolio.Id;

            var review = Review.Create(
                Guid.NewGuid(),
                "Sara",
                5,
                "Amazing experience!",
                staffId,
                staff.FullName,
                serviceId,
                service.Name);

            db.Salons.Add(salon);
            db.SalonServices.Add(service);
            db.StaffMembers.Add(staff);
            db.PortfolioItems.Add(portfolio);
            db.Reviews.Add(review);
            await db.SaveChangesAsync();
        }

        var response = await _client.GetAsync($"/api/v1/salons/{slug}");
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var envelope = await response.Content.ReadFromJsonAsync<ApiResponseEnvelope<SalonPageDto>>(JsonOptions);
        envelope.Should().NotBeNull();
        envelope!.Success.Should().BeTrue();
        var page = envelope.Data;
        page.Id.Should().Be(salonId);
        page.Slug.Should().Be(slug);
        page.Name.Should().Be("Studio Royal");
        page.LogoUrl.Should().Be("https://cdn.example.com/royal-logo.png");
        page.CoverImage.Should().Be("https://cdn.example.com/royal-cover.jpg");
        page.GalleryImages.Should().Equal("https://cdn.example.com/r1.jpg", "https://cdn.example.com/r2.jpg");
        page.Location.Address.Should().Be("Tehran, Elahieh, St 5");
        page.Location.Coordinates.Should().NotBeNull();
        page.Location.Coordinates!.Lat.Should().Be(35.7921);
        page.Location.Coordinates!.Lng.Should().Be(51.4285);
        page.ResidentStaff.Should().ContainSingle(st => st.Id == staffId);
        page.WeeklyHours.Should().NotBeNull();
        page.Services.Should().ContainSingle(s => s.Id == serviceId && s.MinPrice == 300_000m);
        page.Staff.Should().ContainSingle(st => st.Id == staffId);
        page.Portfolio.Should().ContainSingle(p => p.Id == portfolioId);
        page.RatingSummary.TotalReviews.Should().BeGreaterThanOrEqualTo(1);
        page.RatingSummary.AverageRating.Should().Be(5.0);

        // Also verify lookup by Guid id works identically
        var byIdResponse = await _client.GetAsync($"/api/v1/salons/{salonId}");
        byIdResponse.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task GetBySlug_WhenMissingOrArchived_Returns404()
    {
        var archivedSlug = $"arch-{Guid.NewGuid():N}"[..20];
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var salon = Salon.Create("Hidden Salon", archivedSlug, "0215555", "Tehran", DateTime.UtcNow);
            salon.Archive();
            db.Salons.Add(salon);
            await db.SaveChangesAsync();
        }

        var missingResp = await _client.GetAsync("/api/v1/salons/does-not-exist-9999");
        missingResp.StatusCode.Should().Be(HttpStatusCode.NotFound);

        var archivedResp = await _client.GetAsync($"/api/v1/salons/{archivedSlug}");
        archivedResp.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task UpdateProfile_RequiresAdmin_AndUpdatesMediaAndLocation()
    {
        Guid salonId;
        var slug = $"edit-{Guid.NewGuid():N}"[..20];

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var salon = Salon.Create("Editable Salon", slug, "0214444", "Old Address", DateTime.UtcNow);
            db.Salons.Add(salon);
            await db.SaveChangesAsync();
            salonId = salon.Id;
        }

        var updatePayload = new UpdateSalonProfileRequest(
            "Editable Salon V2",
            "02177778888",
            "Tehran, Saadat Abad",
            "Updated salon bio",
            "https://cdn.example.com/v2-logo.png",
            "https://cdn.example.com/v2-cover.jpg",
            new List<string> { "https://cdn.example.com/v2-1.jpg" },
            35.7810,
            51.3750);

        // Unauthenticated -> 401
        var unauthResp = await _client.PutAsJsonAsync($"/api/v1/salons/{salonId}", updatePayload);
        unauthResp.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        // Staff role -> 403
        using var staffClient = _factory.GetClient();
        staffClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", $"mock_staff_{Guid.NewGuid()}");
        var staffResp = await staffClient.PutAsJsonAsync($"/api/v1/salons/{salonId}", updatePayload);
        staffResp.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // Admin role -> 200
        using var adminClient = _factory.GetClient();
        adminClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "mock_admin_token");
        var adminResp = await adminClient.PutAsJsonAsync($"/api/v1/salons/{salonId}", updatePayload);
        adminResp.StatusCode.Should().Be(HttpStatusCode.OK);

        var updated = await adminResp.Content.ReadFromJsonAsync<ApiResponseEnvelope<SalonPageDto>>(JsonOptions);
        updated.Should().NotBeNull();
        updated!.Data.Name.Should().Be("Editable Salon V2");
        updated.Data.LogoUrl.Should().Be("https://cdn.example.com/v2-logo.png");
        updated.Data.Location.Coordinates!.Lat.Should().Be(35.7810);

        // Invalid coordinates -> 400
        var invalidPayload = updatePayload with { Latitude = 120.0, Longitude = 51.0 };
        var badResp = await adminClient.PutAsJsonAsync($"/api/v1/salons/{salonId}", invalidPayload);
        badResp.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    private sealed record ApiResponseEnvelope<T>(T Data, bool Success, string Message);
}
