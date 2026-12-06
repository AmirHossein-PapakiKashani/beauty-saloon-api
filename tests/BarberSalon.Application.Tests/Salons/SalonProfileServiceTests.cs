using BarberSalon.Application.Booking.Interfaces;
using BarberSalon.Application.Common.Exceptions;
using BarberSalon.Application.Common.Interfaces;
using BarberSalon.Application.Portfolio.Interfaces;
using BarberSalon.Application.Reviews.Interfaces;
using BarberSalon.Application.SalonServices.Interfaces;
using BarberSalon.Application.Salons.DTOs;
using BarberSalon.Application.Salons.Interfaces;
using BarberSalon.Application.Salons.Services;
using BarberSalon.Application.Staff.Interfaces;
using BarberSalon.Domain.Booking.Entities;
using BarberSalon.Domain.Portfolio.Entities;
using BarberSalon.Domain.Reviews.Entities;
using BarberSalon.Domain.SalonServices.Entities;
using BarberSalon.Domain.Salons.Entities;
using BarberSalon.Domain.Salons.Repositories;
using BarberSalon.Domain.Staff.Entities;
using FluentAssertions;
using NSubstitute;
using Xunit;

namespace BarberSalon.Application.Tests.Salons;

public class SalonProfileServiceTests
{
    private readonly ISalonRepository _salonRepo = Substitute.For<ISalonRepository>();
    private readonly ISalonServiceRepository _serviceRepo = Substitute.For<ISalonServiceRepository>();
    private readonly IStaffRepository _staffRepo = Substitute.For<IStaffRepository>();
    private readonly IPortfolioRepository _portfolioRepo = Substitute.For<IPortfolioRepository>();
    private readonly IReviewRepository _reviewRepo = Substitute.For<IReviewRepository>();
    private readonly ISalonHourRepository _salonHourRepo = Substitute.For<ISalonHourRepository>();
    private readonly IAppointmentRepository _appointmentRepo = Substitute.For<IAppointmentRepository>();
    private readonly IClock _clock = Substitute.For<IClock>();
    private readonly ISalonCache _salonCache = Substitute.For<ISalonCache>();

    private SalonProfileService CreateService() =>
        new(_salonRepo, _serviceRepo, _staffRepo, _portfolioRepo, _reviewRepo);

    private SalonProfileService CreateFullService(DateTime? utcNow = null)
    {
        _clock.UtcNow.Returns(utcNow ?? new DateTime(2026, 11, 14, 10, 0, 0, DateTimeKind.Utc)); // Saturday 13:30 Tehran
        _salonHourRepo.GetBySalonIdAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(Array.Empty<SalonHour>());
        _salonHourRepo.GetBySalonIdsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>()).Returns(Array.Empty<SalonHour>());
        _appointmentRepo.GetByDateAsync(Arg.Any<DateOnly>(), Arg.Any<CancellationToken>()).Returns(new List<Appointment>());
        _serviceRepo.GetAllActiveAsync(Arg.Any<CancellationToken>()).Returns(new List<SalonService>());
        _staffRepo.GetAllActiveAsync(Arg.Any<CancellationToken>()).Returns(new List<StaffMember>());
        _portfolioRepo.GetAllAsync(null, null, Arg.Any<CancellationToken>()).Returns(new List<PortfolioItem>());
        _reviewRepo.GetAllAsync(null, null, null, Arg.Any<CancellationToken>()).Returns(new List<Review>());

        return new(_salonRepo, _serviceRepo, _staffRepo, _portfolioRepo, _reviewRepo,
            _salonHourRepo, _appointmentRepo, _clock, _salonCache);
    }

    [Fact]
    public async Task GetSalonPageBySlugAsync_WhenActiveSalonWithScopedDataExists_ReturnsFullProfile()
    {
        var salon = Salon.Create(
            "Luminous Beauty",
            "luminous",
            "02188889999",
            "Tehran, Jordan, St 12",
            DateTime.UtcNow,
            description: "Premium hair & beauty studio",
            logoUrl: "https://cdn.example.com/logo.png",
            coverImageUrl: "https://cdn.example.com/cover.jpg",
            imageUrls: new List<string> { "https://cdn.example.com/1.jpg" },
            latitude: 35.7575,
            longitude: 51.4100);

        var otherSalonId = Guid.NewGuid();

        var myService = SalonService.Create("Haircut", "Precision cut", 45, 150_000m, "haircut");
        myService.AssignToSalon(salon.Id);
        var otherService = SalonService.Create("Other Cut", "Other", 30, 100_000m, "haircut");
        otherService.AssignToSalon(otherSalonId);

        var myStaff = StaffMember.Create("Ali Karimi", "ali-karimi", "09121111111", "Master barber", "Senior Barber", 8,
            serviceIds: new List<Guid> { myService.Id },
            servicePrices: new Dictionary<Guid, decimal> { [myService.Id] = 200_000m });
        myStaff.AssignToSalon(salon.Id);
        var otherStaff = StaffMember.Create("Sara Other", "sara-other", "09122222222", "Stylist", "Stylist", 4);
        otherStaff.AssignToSalon(otherSalonId);

        var myPortfolio = PortfolioItem.Create("Classic Fade", "haircut", "/b1.jpg", "/a1.jpg", "Clean fade", myStaff.Id);
        myPortfolio.AssignToSalon(salon.Id);
        var unpublishedPortfolio = PortfolioItem.Create("Draft Fade", "haircut", "/b2.jpg", "/a2.jpg", "Draft", myStaff.Id);
        unpublishedPortfolio.AssignToSalon(salon.Id);
        unpublishedPortfolio.TogglePublished();
        var otherPortfolio = PortfolioItem.Create("Other Work", "color", "/b3.jpg", "/a3.jpg", "Other", otherStaff.Id);
        otherPortfolio.AssignToSalon(otherSalonId);

        var myReview = Review.Create(Guid.NewGuid(), "Reza", 5, "Great!", myStaff.Id, myStaff.FullName, myService.Id, myService.Name);
        var hiddenReview = Review.Create(Guid.NewGuid(), "Mina", 1, "Hidden", myStaff.Id, myStaff.FullName, myService.Id, myService.Name);
        hiddenReview.UpdateStatus("hidden");
        var otherReview = Review.Create(Guid.NewGuid(), "Nima", 2, "Other salon", otherStaff.Id, otherStaff.FullName, otherService.Id, otherService.Name);

        _salonRepo.GetBySlugAsync("luminous", Arg.Any<CancellationToken>()).Returns(salon);
        _salonRepo.CountAsync(null, Arg.Any<CancellationToken>()).Returns(2);
        _serviceRepo.GetAllActiveAsync(Arg.Any<CancellationToken>()).Returns(new List<SalonService> { myService, otherService });
        _staffRepo.GetAllActiveAsync(Arg.Any<CancellationToken>()).Returns(new List<StaffMember> { myStaff, otherStaff });
        _portfolioRepo.GetAllAsync(null, null, Arg.Any<CancellationToken>()).Returns(new List<PortfolioItem> { myPortfolio, unpublishedPortfolio, otherPortfolio });
        _reviewRepo.GetAllAsync(null, null, null, Arg.Any<CancellationToken>()).Returns(new List<Review> { myReview, hiddenReview, otherReview });

        var sut = CreateService();
        var page = await sut.GetSalonPageBySlugAsync("luminous");

        page.Id.Should().Be(salon.Id);
        page.Name.Should().Be("Luminous Beauty");
        page.Slug.Should().Be("luminous");
        page.PhoneNumber.Should().Be("02188889999");
        page.Description.Should().Be("Premium hair & beauty studio");
        page.LogoUrl.Should().Be("https://cdn.example.com/logo.png");
        page.CoverImage.Should().Be("https://cdn.example.com/cover.jpg");
        page.GalleryImages.Should().Equal("https://cdn.example.com/1.jpg");
        page.Location.Address.Should().Be("Tehran, Jordan, St 12");
        page.Location.Coordinates.Should().NotBeNull();
        page.Location.Coordinates!.Lat.Should().Be(35.7575);
        page.Location.Coordinates!.Lng.Should().Be(51.4100);
        page.ResidentStaff.Should().ContainSingle(rs => rs.Id == myStaff.Id && rs.ExperienceYears == 8);
        page.WeeklyHours.Should().NotBeNull();

        page.Services.Should().ContainSingle(s => s.Id == myService.Id);
        page.Services[0].MinPrice.Should().Be(200_000m);
        page.Staff.Should().ContainSingle(st => st.Id == myStaff.Id);
        page.Portfolio.Should().ContainSingle(p => p.Id == myPortfolio.Id);
        page.RatingSummary.TotalReviews.Should().Be(1);
        page.RatingSummary.AverageRating.Should().Be(5.0);
    }

    [Fact]
    public async Task GetSalonPageBySlugAsync_WhenSingleSalonLegacyDataWithoutSalonId_IncludesUnassignedData()
    {
        var salon = Salon.Create("Luminous", "luminous", "0218888", "Tehran", DateTime.UtcNow);
        var legacyService = SalonService.Create("Haircut", "Desc", 30, 100_000m, "haircut");
        var legacyStaff = StaffMember.Create("Ali", "ali", "09121111111", "Bio", "Barber", 5);
        var legacyPortfolio = PortfolioItem.Create("Work", "haircut", "/b.jpg", "/a.jpg");
        var legacyReview = Review.Create(Guid.NewGuid(), "User", 4, "Good", legacyStaff.Id, legacyStaff.FullName);

        _salonRepo.GetBySlugAsync("luminous", Arg.Any<CancellationToken>()).Returns(salon);
        _salonRepo.CountAsync(null, Arg.Any<CancellationToken>()).Returns(1);
        _serviceRepo.GetAllActiveAsync(Arg.Any<CancellationToken>()).Returns(new List<SalonService> { legacyService });
        _staffRepo.GetAllActiveAsync(Arg.Any<CancellationToken>()).Returns(new List<StaffMember> { legacyStaff });
        _portfolioRepo.GetAllAsync(null, null, Arg.Any<CancellationToken>()).Returns(new List<PortfolioItem> { legacyPortfolio });
        _reviewRepo.GetAllAsync(null, null, null, Arg.Any<CancellationToken>()).Returns(new List<Review> { legacyReview });

        var sut = CreateService();
        var page = await sut.GetSalonPageBySlugAsync("luminous");

        page.Services.Should().ContainSingle(s => s.Id == legacyService.Id);
        page.Staff.Should().ContainSingle(st => st.Id == legacyStaff.Id);
        page.Portfolio.Should().ContainSingle(p => p.Id == legacyPortfolio.Id);
        page.RatingSummary.TotalReviews.Should().Be(1);
        page.RatingSummary.AverageRating.Should().Be(4.0);
    }

    [Fact]
    public async Task GetSalonPageBySlugAsync_WhenMissingOrArchived_ThrowsNotFoundException()
    {
        var archived = Salon.Create("Old", "old", "021111", "Addr", DateTime.UtcNow);
        archived.Archive();

        _salonRepo.GetBySlugAsync("missing", Arg.Any<CancellationToken>()).Returns((Salon?)null);
        _salonRepo.GetBySlugAsync("old", Arg.Any<CancellationToken>()).Returns(archived);

        var sut = CreateService();

        await Assert.ThrowsAsync<NotFoundException>(() => sut.GetSalonPageBySlugAsync("missing"));
        await Assert.ThrowsAsync<NotFoundException>(() => sut.GetSalonPageBySlugAsync("old"));
    }

    [Fact]
    public async Task GetActiveSalonsAsync_FiltersBySearchAcrossNameSlugAndAddress()
    {
        var s1 = Salon.Create("Luminous Jordan", "luminous-jordan", "021111", "Jordan St", DateTime.UtcNow);
        var s2 = Salon.Create("Rose Studio", "rose-studio", "021222", "Saadat Abad", DateTime.UtcNow);

        _salonRepo.GetAllAsync(false, Arg.Any<CancellationToken>()).Returns(new List<Salon> { s1, s2 });

        var sut = CreateService();
        var filtered = await sut.GetActiveSalonsAsync(search: "jordan");

        filtered.Items.Should().ContainSingle(x => x.Id == s1.Id);
        filtered.TotalCount.Should().Be(1);
    }

    [Fact]
    public async Task GetActiveSalonsAsync_SupportsDistrictCityOpenNowAndPagination()
    {
        var s1 = Salon.Create("سالن زعفرانیه", "zaferanieh", "02122018890", "تهران، زعفرانیه", DateTime.UtcNow,
            district: "zaferanieh", city: "تهران");
        var s2 = Salon.Create("سالن نیاوران", "niavaran", "02122804412", "تهران، باهنر", DateTime.UtcNow,
            district: "niavaran", city: "تهران");
        var s3 = Salon.Create("سالن شهرک غرب", "shahrak", "02188376050", "تهران، دادمان", DateTime.UtcNow,
            district: "shahrak", city: "تهران");

        _salonRepo.GetAllAsync(false, Arg.Any<CancellationToken>()).Returns(new List<Salon> { s1, s2, s3 });

        // Saturday 13:30 Asia/Tehran -> 10:00 UTC
        var sut = CreateFullService(new DateTime(2026, 11, 14, 10, 0, 0, DateTimeKind.Utc));
        _salonHourRepo.GetBySalonIdsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(new List<SalonHour>
            {
                SalonHour.Create(s1.Id, DayOfWeek.Saturday, new TimeOnly(10, 0), new TimeOnly(22, 30), false),
                SalonHour.Create(s2.Id, DayOfWeek.Saturday, null, null, true),
                SalonHour.Create(s3.Id, DayOfWeek.Saturday, new TimeOnly(10, 0), new TimeOnly(22, 30), false)
            });

        var paged = await sut.GetActiveSalonsAsync(openNow: true, page: 2, pageSize: 1);
        paged.TotalCount.Should().Be(2);
        paged.TotalPages.Should().Be(2);
        paged.Page.Should().Be(2);
        paged.PageSize.Should().Be(1);
        paged.Items.Should().ContainSingle(x => x.Id == s3.Id && x.IsOpen);

        var byDistrict = await sut.GetActiveSalonsAsync(district: "niavaran", city: "تهران");
        byDistrict.TotalCount.Should().Be(1);
        byDistrict.Items[0].Slug.Should().Be("niavaran");
        byDistrict.Items[0].IsOpen.Should().BeFalse();
    }

    [Fact]
    public async Task UpdateSalonProfileAsync_UpdatesMediaLocationAndPersists()
    {
        var salon = Salon.Create("Luminous", "luminous", "021111", "Old Address", DateTime.UtcNow);
        _salonRepo.GetByIdAsync(salon.Id, Arg.Any<CancellationToken>()).Returns(salon);
        _salonRepo.CountAsync(null, Arg.Any<CancellationToken>()).Returns(1);
        _serviceRepo.GetAllActiveAsync(Arg.Any<CancellationToken>()).Returns(new List<SalonService>());
        _staffRepo.GetAllActiveAsync(Arg.Any<CancellationToken>()).Returns(new List<StaffMember>());
        _portfolioRepo.GetAllAsync(null, null, Arg.Any<CancellationToken>()).Returns(new List<PortfolioItem>());
        _reviewRepo.GetAllAsync(null, null, null, Arg.Any<CancellationToken>()).Returns(new List<Review>());

        var sut = CreateService();
        var request = new UpdateSalonProfileRequest(
            "Luminous Updated",
            "0219999",
            "New Address",
            "Updated desc",
            "https://cdn.example.com/logo.png",
            "https://cdn.example.com/cover.jpg",
            new List<string> { "https://cdn.example.com/img1.jpg" },
            35.75,
            51.41);

        var result = await sut.UpdateSalonProfileAsync(salon.Id, request);

        result.Name.Should().Be("Luminous Updated");
        result.LogoUrl.Should().Be("https://cdn.example.com/logo.png");
        result.CoverImage.Should().Be("https://cdn.example.com/cover.jpg");
        result.GalleryImages.Should().Equal("https://cdn.example.com/img1.jpg");
        result.Location.Coordinates!.Lat.Should().Be(35.75);
        result.Location.Coordinates!.Lng.Should().Be(51.41);
        await _salonRepo.Received(1).UpdateAsync(salon, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task UpdateAdminSalonSettingsAsync_WithInvalidFields_ThrowsValidationExceptionWithAllErrors()
    {
        var salon = Salon.Create("سالن زعفرانیه", "zaferanieh", "02122018890", "آدرس معتبر بیش از ده کاراکتر", DateTime.UtcNow);
        _salonRepo.GetBySlugAsync("zaferanieh", Arg.Any<CancellationToken>()).Returns(salon);

        var sut = CreateFullService();
        var invalidRequest = new UpdateAdminSalonSettingsRequest(
            Name: "ab",
            Subtitle: null,
            LogoUrl: "invalid-url",
            CoverImage: "",
            Description: null,
            Location: new UpdateAdminSalonLocationRequest("کوتاه", "", "not-a-map-url", null),
            PhoneNumber: "123");

        var act = () => sut.UpdateAdminSalonSettingsAsync("zaferanieh", invalidRequest);

        var ex = (await act.Should().ThrowAsync<ValidationException>()).Which;
        ex.Errors.Should().NotBeNull();
        ex.Errors!.Count.Should().BeGreaterThanOrEqualTo(5);
    }

    [Fact]
    public async Task UpdateAdminSalonSettingsAsync_WithValidPayload_PersistsAndInvalidatesCache()
    {
        var salon = Salon.Create("سالن زعفرانیه", "zaferanieh", "02122018890", "آدرس معتبر بیش از ده کاراکتر", DateTime.UtcNow);
        _salonRepo.GetBySlugAsync("zaferanieh", Arg.Any<CancellationToken>()).Returns(salon);

        var sut = CreateFullService();
        var request = new UpdateAdminSalonSettingsRequest(
            Name: "سالن رویال زعفرانیه",
            Subtitle: "آتلیه پرچمدار سلطنتی",
            LogoUrl: "https://storage.luminous.ir/salons/logos/zaferanieh-logo.png",
            CoverImage: "https://storage.luminous.ir/salons/covers/zaferanieh-cover.jpg",
            Description: "معرفی سالن زعفرانیه",
            Location: new UpdateAdminSalonLocationRequest(
                "خیابان زعفرانیه، روبروی مرکز تجاری پالادیوم، طبقه ۳",
                "تهران",
                "https://neshan.org/maps/@35.807,51.417,16z",
                new SalonCoordinatesDto(35.807, 51.417)),
            PhoneNumber: "۰۲۱-۲۲۰۱۸۸۹۰");

        var result = await sut.UpdateAdminSalonSettingsAsync("zaferanieh", request);

        result.Slug.Should().Be("zaferanieh");
        salon.Name.Should().Be("سالن رویال زعفرانیه");
        salon.MapUrl.Should().Be("https://neshan.org/maps/@35.807,51.417,16z");
        await _salonRepo.Received(1).UpdateAsync(salon, Arg.Any<CancellationToken>());
        _salonCache.Received(1).InvalidateAll();
    }
}
