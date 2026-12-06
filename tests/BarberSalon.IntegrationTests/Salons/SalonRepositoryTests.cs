using BarberSalon.Domain.Salons.Entities;
using BarberSalon.Infrastructure.Persistence;
using BarberSalon.Infrastructure.Persistence.Repositories;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BarberSalon.IntegrationTests.Salons;

public class SalonRepositoryTests
{
    private AppDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new AppDbContext(options);
    }

    [Fact]
    public async Task AddAndGetByIdAsync_ShouldPersistAndRetrieveSalon()
    {
        var context = CreateContext();
        var repo = new SalonRepository(context);
        var salon = Salon.Create("Elite Barber", "elite-barber", "0219999", "Tehran", DateTime.UtcNow);

        await repo.AddAsync(salon);
        var fetched = await repo.GetByIdAsync(salon.Id);

        fetched.Should().NotBeNull();
        fetched!.Name.Should().Be("Elite Barber");
        fetched.Slug.Should().Be("elite-barber");
    }

    [Fact]
    public async Task SlugExistsAsync_ShouldDetectDuplicateSlug()
    {
        var context = CreateContext();
        var repo = new SalonRepository(context);
        var salon = Salon.Create("Elite Barber", "elite-barber", "0219999", "Tehran", DateTime.UtcNow);
        await repo.AddAsync(salon);

        var exists = await repo.SlugExistsAsync("elite-barber");
        var otherExists = await repo.SlugExistsAsync("other-slug");

        exists.Should().BeTrue();
        otherExists.Should().BeFalse();
    }

    [Fact]
    public async Task AddAndGetBySlugAsync_ShouldPersistMediaAndLocation()
    {
        var context = CreateContext();
        var repo = new SalonRepository(context);
        var salon = Salon.Create(
            "Luminous Salon",
            "Luminous-Salon",
            "02188887777",
            "Tehran, Jordan",
            DateTime.UtcNow,
            description: "Luxury salon",
            logoUrl: "https://cdn.example.com/logo.png",
            coverImageUrl: "https://cdn.example.com/cover.jpg",
            imageUrls: new List<string> { "https://cdn.example.com/1.jpg", "https://cdn.example.com/2.jpg" },
            latitude: 35.7575,
            longitude: 51.4100);

        await repo.AddAsync(salon);

        var fetched = await repo.GetBySlugAsync("luminous-salon");

        fetched.Should().NotBeNull();
        fetched!.LogoUrl.Should().Be("https://cdn.example.com/logo.png");
        fetched.CoverImageUrl.Should().Be("https://cdn.example.com/cover.jpg");
        fetched.ImageUrls.Should().Equal("https://cdn.example.com/1.jpg", "https://cdn.example.com/2.jpg");
        fetched.Latitude.Should().Be(35.7575);
        fetched.Longitude.Should().Be(51.4100);
    }

    [Fact]
    public async Task AddAndGetBySlugAsync_ShouldPersistSpecMetadataFields()
    {
        var context = CreateContext();
        var repo = new SalonRepository(context);
        var salon = Salon.Create(
            "سالن زعفرانیه",
            "zaferanieh",
            "02122018890",
            "خیابان زعفرانیه، پالادیوم",
            DateTime.UtcNow,
            subtitle: "آتلیه سلطنتی",
            district: "zaferanieh",
            city: "تهران",
            mapUrl: "https://maps.google.com/?q=35.807,51.417",
            badge: "آتلیه پرچمدار",
            rating: 4.9,
            reviewCount: 184);

        await repo.AddAsync(salon);
        var fetched = await repo.GetBySlugAsync("zaferanieh");

        fetched.Should().NotBeNull();
        fetched!.Subtitle.Should().Be("آتلیه سلطنتی");
        fetched.District.Should().Be("zaferanieh");
        fetched.City.Should().Be("تهران");
        fetched.MapUrl.Should().Be("https://maps.google.com/?q=35.807,51.417");
        fetched.Badge.Should().Be("آتلیه پرچمدار");
        fetched.Rating.Should().Be(4.9);
        fetched.ReviewCount.Should().Be(184);
    }

    [Fact]
    public async Task SalonHourRepository_ShouldPersistAndReplaceWeeklyHours()
    {
        var context = CreateContext();
        var hourRepo = new SalonHourRepository(context);
        var salonId = Guid.NewGuid();

        var initial = new List<SalonHour>
        {
            SalonHour.Create(salonId, DayOfWeek.Saturday, new TimeOnly(10, 0), new TimeOnly(22, 30), false),
            SalonHour.Create(salonId, DayOfWeek.Friday, null, null, true, "صرفاً نوبت‌های VIP")
        };

        await hourRepo.ReplaceForSalonAsync(salonId, initial);
        var fetched = await hourRepo.GetBySalonIdAsync(salonId);
        fetched.Should().HaveCount(2);

        var updated = new List<SalonHour>
        {
            SalonHour.Create(salonId, DayOfWeek.Thursday, new TimeOnly(9, 0), new TimeOnly(23, 0), false)
        };
        await hourRepo.ReplaceForSalonAsync(salonId, updated);
        var fetchedAfter = await hourRepo.GetBySalonIdAsync(salonId);
        fetchedAfter.Should().ContainSingle(h => h.DayOfWeek == DayOfWeek.Thursday);
    }
}
