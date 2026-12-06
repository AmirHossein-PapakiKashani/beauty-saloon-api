using BarberSalon.Domain.Common;
using BarberSalon.Domain.Portfolio.Entities;
using BarberSalon.Domain.SalonServices.Entities;
using BarberSalon.Domain.Salons.Entities;
using BarberSalon.Domain.Staff.Entities;
using FluentAssertions;
using Xunit;

namespace BarberSalon.Domain.Tests.Salons;

public class SalonTests
{
    [Fact]
    public void Create_WithValidParameters_ShouldInitializeCorrectly()
    {
        var now = DateTime.UtcNow;
        var ownerId = Guid.NewGuid();

        var salon = Salon.Create(
            "VIP Barber",
            "vip-barber",
            "02188889999",
            "Tehran, Valiasr St",
            now,
            ownerId,
            "Luxury salon branch");

        salon.Name.Should().Be("VIP Barber");
        salon.Slug.Should().Be("vip-barber");
        salon.PhoneNumber.Should().Be("02188889999");
        salon.Address.Should().Be("Tehran, Valiasr St");
        salon.OwnerUserId.Should().Be(ownerId);
        salon.Description.Should().Be("Luxury salon branch");
        salon.IsActive.Should().BeTrue();
    }

    [Theory]
    [InlineData("", "slug", "021", "addr")]
    [InlineData("Name", "", "021", "addr")]
    [InlineData("Name", "slug", "", "addr")]
    [InlineData("Name", "slug", "021", "")]
    public void Create_WithMissingRequiredFields_ShouldThrowDomainException(
        string name, string slug, string phone, string address)
    {
        var act = () => Salon.Create(name, slug, phone, address, DateTime.UtcNow);
        act.Should().Throw<DomainException>();
    }

    [Fact]
    public void Archive_WhenActive_ShouldSetIsActiveFalse()
    {
        var now = DateTime.UtcNow;
        var salon = Salon.Create("VIP Barber", "vip-barber", "02188889999", "Address", now);

        salon.Archive();

        salon.IsActive.Should().BeFalse();
        salon.UpdatedAt.Should().BeOnOrAfter(now);
    }

    [Fact]
    public void Archive_WhenAlreadyArchived_ShouldThrowDomainException()
    {
        var salon = Salon.Create("VIP Barber", "vip-barber", "02188889999", "Address", DateTime.UtcNow);
        salon.Archive();

        var act = () => salon.Archive();
        act.Should().Throw<DomainException>().WithMessage("This salon is already archived.");
    }

    [Fact]
    public void Activate_WhenArchived_ShouldSetIsActiveTrue()
    {
        var salon = Salon.Create("VIP Barber", "vip-barber", "02188889999", "Address", DateTime.UtcNow);
        salon.Archive();

        salon.Activate();

        salon.IsActive.Should().BeTrue();
    }

    [Fact]
    public void UpdateDetails_WithValidData_ShouldUpdatePropertiesAndTouch()
    {
        var now = DateTime.UtcNow;
        var salon = Salon.Create("Old Name", "old-slug", "021111", "Old Address", now);

        salon.UpdateDetails("New Name", "021222", "New Address", "New Desc");

        salon.Name.Should().Be("New Name");
        salon.PhoneNumber.Should().Be("021222");
        salon.Address.Should().Be("New Address");
        salon.Description.Should().Be("New Desc");
        salon.UpdatedAt.Should().BeOnOrAfter(now);
    }

    [Fact]
    public void Create_WithMediaAndCoordinates_ShouldInitializeMediaAndLocation()
    {
        var now = DateTime.UtcNow;
        var salon = Salon.Create(
            "Luminous Beauty",
            "luminous",
            "02188889999",
            "Tehran, Jordan",
            now,
            null,
            "Full luxury salon",
            "https://cdn.example.com/logo.png",
            "https://cdn.example.com/cover.jpg",
            new List<string> { " https://cdn.example.com/1.jpg ", "", "https://cdn.example.com/2.jpg" },
            35.7575,
            51.4100);

        salon.LogoUrl.Should().Be("https://cdn.example.com/logo.png");
        salon.CoverImageUrl.Should().Be("https://cdn.example.com/cover.jpg");
        salon.ImageUrls.Should().Equal("https://cdn.example.com/1.jpg", "https://cdn.example.com/2.jpg");
        salon.Latitude.Should().Be(35.7575);
        salon.Longitude.Should().Be(51.4100);
    }

    [Theory]
    [InlineData(35.7, null)]
    [InlineData(null, 51.4)]
    [InlineData(-90.1, 51.4)]
    [InlineData(90.1, 51.4)]
    [InlineData(35.7, -180.1)]
    [InlineData(35.7, 180.1)]
    [InlineData(double.NaN, 51.4)]
    [InlineData(35.7, double.PositiveInfinity)]
    public void Create_WithInvalidCoordinates_ShouldThrowDomainException(double? lat, double? lng)
    {
        var act = () => Salon.Create(
            "Luminous",
            "luminous",
            "02188889999",
            "Tehran",
            DateTime.UtcNow,
            latitude: lat,
            longitude: lng);

        act.Should().Throw<DomainException>();
    }

    [Fact]
    public void Create_WithTooManyGalleryImages_ShouldThrowDomainException()
    {
        var images = Enumerable.Range(1, 21)
            .Select(i => $"https://cdn.example.com/{i}.jpg")
            .ToList();

        var act = () => Salon.Create(
            "Luminous",
            "luminous",
            "02188889999",
            "Tehran",
            DateTime.UtcNow,
            imageUrls: images);

        act.Should().Throw<DomainException>();
    }

    [Fact]
    public void UpdateProfile_ShouldUpdateAllFieldsIncludingMediaAndLocation()
    {
        var now = DateTime.UtcNow;
        var salon = Salon.Create("Luminous", "luminous", "021111", "Old Address", now);

        salon.UpdateProfile(
            "Luminous VIP",
            "021222",
            "Tehran, Elahieh",
            "Updated description",
            "https://cdn.example.com/new-logo.png",
            "https://cdn.example.com/new-cover.jpg",
            new List<string> { "https://cdn.example.com/g1.jpg" },
            35.7900,
            51.4300);

        salon.Name.Should().Be("Luminous VIP");
        salon.PhoneNumber.Should().Be("021222");
        salon.Address.Should().Be("Tehran, Elahieh");
        salon.Description.Should().Be("Updated description");
        salon.LogoUrl.Should().Be("https://cdn.example.com/new-logo.png");
        salon.CoverImageUrl.Should().Be("https://cdn.example.com/new-cover.jpg");
        salon.ImageUrls.Should().Equal("https://cdn.example.com/g1.jpg");
        salon.Latitude.Should().Be(35.7900);
        salon.Longitude.Should().Be(51.4300);
    }

    [Fact]
    public void UpdateDetails_ShouldPreserveExistingMediaAndLocation()
    {
        var salon = Salon.Create(
            "Luminous",
            "luminous",
            "021111",
            "Old Address",
            DateTime.UtcNow,
            logoUrl: "https://cdn.example.com/logo.png",
            coverImageUrl: "https://cdn.example.com/cover.jpg",
            imageUrls: new List<string> { "https://cdn.example.com/1.jpg" },
            latitude: 35.7,
            longitude: 51.4);

        salon.UpdateDetails("New Name", "021222", "New Address", "New Desc");

        salon.LogoUrl.Should().Be("https://cdn.example.com/logo.png");
        salon.CoverImageUrl.Should().Be("https://cdn.example.com/cover.jpg");
        salon.ImageUrls.Should().Equal("https://cdn.example.com/1.jpg");
        salon.Latitude.Should().Be(35.7);
        salon.Longitude.Should().Be(51.4);
    }

    [Fact]
    public void AssignToSalon_OnServiceStaffPortfolio_ShouldSetOrClearSalonId()
    {
        var salonId = Guid.NewGuid();
        var service = SalonService.Create("Haircut", "Desc", 30, 100000m, "haircut");
        var staff = StaffMember.Create("Ali", "ali", "09121111111", "Bio", "Stylist", 5);
        var portfolio = PortfolioItem.Create("Fade", "haircut", "/b.jpg", "/a.jpg");

        service.AssignToSalon(salonId);
        staff.AssignToSalon(salonId);
        portfolio.AssignToSalon(salonId);

        service.SalonId.Should().Be(salonId);
        staff.SalonId.Should().Be(salonId);
        portfolio.SalonId.Should().Be(salonId);

        var actService = () => service.AssignToSalon(Guid.Empty);
        var actStaff = () => staff.AssignToSalon(Guid.Empty);
        var actPortfolio = () => portfolio.AssignToSalon(Guid.Empty);

        actService.Should().Throw<DomainException>();
        actStaff.Should().Throw<DomainException>();
        actPortfolio.Should().Throw<DomainException>();
    }

    [Fact]
    public void Create_WithSpecIdentityAndLocationFields_ShouldInitializeCorrectly()
    {
        var salon = Salon.Create(
            "سالن زعفرانیه",
            "zaferanieh",
            "02122018890",
            "خیابان زعفرانیه، روبروی مرکز تجاری پالادیوم، عمارت لومینوس، طبقه ۳",
            DateTime.UtcNow,
            description: "سالن زعفرانیه پرچمدار کلوب لومینوس",
            logoUrl: "https://storage.luminous.ir/salons/logos/zaferanieh.png",
            coverImageUrl: "https://storage.luminous.ir/salons/covers/zaferanieh.jpg",
            latitude: 35.807,
            longitude: 51.417,
            subtitle: "آتلیه سلطنتی",
            district: "Zaferanieh",
            city: "تهران",
            mapUrl: "https://maps.google.com/?q=35.807,51.417",
            badge: "آتلیه پرچمدار (Flagship)",
            rating: 4.9,
            reviewCount: 184);

        salon.Subtitle.Should().Be("آتلیه سلطنتی");
        salon.District.Should().Be("zaferanieh");
        salon.City.Should().Be("تهران");
        salon.MapUrl.Should().Be("https://maps.google.com/?q=35.807,51.417");
        salon.Badge.Should().Be("آتلیه پرچمدار (Flagship)");
        salon.Rating.Should().Be(4.9);
        salon.ReviewCount.Should().Be(184);
    }

    [Theory]
    [InlineData("not-a-url")]
    [InlineData("ftp://maps.google.com/test")]
    public void Create_WithInvalidMapUrl_ShouldThrowDomainException(string invalidMapUrl)
    {
        var act = () => Salon.Create(
            "Luminous",
            "luminous",
            "02122018890",
            "Tehran, Zaferanieh",
            DateTime.UtcNow,
            mapUrl: invalidMapUrl);

        act.Should().Throw<DomainException>();
    }

    [Fact]
    public void UpdateAdminSettings_WithValidPayload_ShouldUpdateIdentityLocationAndMedia()
    {
        var salon = Salon.Create("سالن زعفرانیه", "zaferanieh", "02122018890", "آدرس قبلی با طول کافی", DateTime.UtcNow);

        salon.UpdateAdminSettings(
            name: "سالن رویال زعفرانیه",
            subtitle: "آتلیه پرچمدار سلطنتی",
            logoUrl: "https://storage.luminous.ir/salons/logos/zaferanieh-logo.png",
            coverImageUrl: "https://storage.luminous.ir/salons/covers/zaferanieh-cover.jpg",
            description: "معرفی کامل سالن",
            address: "خیابان زعفرانیه، روبروی مرکز تجاری پالادیوم، طبقه ۳",
            city: "تهران",
            mapUrl: "https://neshan.org/maps/@35.807,51.417,16z",
            latitude: 35.807,
            longitude: 51.417,
            phoneNumber: "۰۲۱-۲۲۰۱۸۸۹۰",
            district: "zaferanieh",
            badge: "آتلیه پرچمدار");

        salon.Name.Should().Be("سالن رویال زعفرانیه");
        salon.Subtitle.Should().Be("آتلیه پرچمدار سلطنتی");
        salon.LogoUrl.Should().Be("https://storage.luminous.ir/salons/logos/zaferanieh-logo.png");
        salon.CoverImageUrl.Should().Be("https://storage.luminous.ir/salons/covers/zaferanieh-cover.jpg");
        salon.Address.Should().Be("خیابان زعفرانیه، روبروی مرکز تجاری پالادیوم، طبقه ۳");
        salon.City.Should().Be("تهران");
        salon.MapUrl.Should().Be("https://neshan.org/maps/@35.807,51.417,16z");
        salon.District.Should().Be("zaferanieh");
        salon.Badge.Should().Be("آتلیه پرچمدار");
        salon.PhoneNumber.Should().Be("۰۲۱-۲۲۰۱۸۸۹۰");
    }
}
