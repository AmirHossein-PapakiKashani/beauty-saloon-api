using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BarberSalon.Domain.Booking.Entities;
using BarberSalon.Domain.Booking.ValueObjects;
using BarberSalon.Domain.Reviews.Entities;
using BarberSalon.Domain.SalonServices.Entities;
using BarberSalon.Domain.Staff.Entities;
using BarberSalon.Infrastructure.Persistence;
using BarberSalon.IntegrationTests.Helpers;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BarberSalon.IntegrationTests.Booking;

public sealed class StaffComparisonAvailabilityTests : IClassFixture<BarberSalonWebFactory>
{
    private readonly BarberSalonWebFactory _factory;
    private readonly HttpClient _client;
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    public StaffComparisonAvailabilityTests(BarberSalonWebFactory factory)
    {
        _factory = factory;
        _client = factory.GetClient();
    }

    private static string FutureDate(int days = 12) =>
        DateOnly.FromDateTime(DateTime.UtcNow.AddDays(days)).ToString("yyyy-MM-dd");

    [Fact]
    public async Task GetStaff_WithMultipleServiceIds_FiltersIntersectionAndIncludesScores()
    {
        Guid serviceAId;
        Guid serviceBId;
        Guid eligibleStaffId;
        Guid partialStaffId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var serviceA = SalonService.Create("کوتاهی تخصصی", "", 30, 180000m, "Haircut");
            var serviceB = SalonService.Create("رنگ و مش", "", 60, 420000m, "Color");

            var eligible = StaffMember.Create(
                "آرایشگر جامع",
                $"full-multi-{Guid.NewGuid():N}",
                $"0912{Random.Shared.Next(1000000, 9999999)}",
                "",
                "Master Stylist",
                8,
                serviceIds: [serviceA.Id, serviceB.Id]);
            // Use reflection or API after creation if needed; SetSalonScore will exist once implemented
            var partial = StaffMember.Create(
                "فقط کوتاهی",
                $"partial-multi-{Guid.NewGuid():N}",
                $"0912{Random.Shared.Next(1000000, 9999999)}",
                "",
                "Barber",
                4,
                serviceIds: [serviceA.Id]);

            var review1 = Review.Create(Guid.NewGuid(), "نگار", 5, "عالی", eligible.Id, eligible.FullName, serviceA.Id, serviceA.Name);
            var review2 = Review.Create(Guid.NewGuid(), "سارا", 4, "خوب", eligible.Id, eligible.FullName, serviceB.Id, serviceB.Name);
            var hiddenReview = Review.Create(Guid.NewGuid(), "ناشناس", 1, "مخفی", eligible.Id, eligible.FullName, serviceA.Id, serviceA.Name);
            hiddenReview.UpdateStatus("hidden");

            db.AddRange(serviceA, serviceB, eligible, partial, review1, review2, hiddenReview);
            await db.SaveChangesAsync();

            serviceAId = serviceA.Id;
            serviceBId = serviceB.Id;
            eligibleStaffId = eligible.Id;
            partialStaffId = partial.Id;
        }

        // Repeated query parameters
        var repeatedRes = await _client.GetAsync($"/api/v1/staff?serviceIds={serviceAId}&serviceIds={serviceBId}");
        repeatedRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var repeatedData = (await repeatedRes.Content.ReadFromJsonAsync<JsonElement>(JsonOptions)).GetProperty("data");
        var repeatedIds = repeatedData.EnumerateArray().Select(x => x.GetProperty("id").GetGuid()).ToList();
        repeatedIds.Should().Contain(eligibleStaffId);
        repeatedIds.Should().NotContain(partialStaffId);

        var eligibleItem = repeatedData.EnumerateArray().Single(x => x.GetProperty("id").GetGuid() == eligibleStaffId);
        eligibleItem.GetProperty("customerRatingAverage").GetDecimal().Should().Be(4.5m);
        eligibleItem.GetProperty("customerReviewCount").GetInt32().Should().Be(2);

        // Comma-separated query parameter
        var commaRes = await _client.GetAsync($"/api/v1/staff?serviceIds={serviceAId},{serviceBId}");
        commaRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var commaIds = (await commaRes.Content.ReadFromJsonAsync<JsonElement>(JsonOptions)).GetProperty("data")
            .EnumerateArray().Select(x => x.GetProperty("id").GetGuid()).ToList();
        commaIds.Should().Contain(eligibleStaffId);
        commaIds.Should().NotContain(partialStaffId);
    }

    [Fact]
    public async Task GetTimeSlots_WithServiceIds_ChecksCombinedDurationAndEligibleStaffOnly()
    {
        var dateStr = FutureDate(15);
        var date = DateOnly.Parse(dateStr);
        Guid serviceAId;
        Guid serviceBId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var serviceA = SalonService.Create("کوتاهی 60دقیقه", "", 60, 200000m, "Haircut");
            var serviceB = SalonService.Create("براشینگ 30دقیقه", "", 30, 150000m, "Styling");

            // Eligible staff performs BOTH (total 90 minutes), booked 10:00-10:30
            var eligible = StaffMember.Create(
                "متخصص دوتایی",
                $"eligible-slot-{Guid.NewGuid():N}",
                $"0912{Random.Shared.Next(1000000, 9999999)}",
                "",
                "Stylist",
                6,
                serviceIds: [serviceA.Id, serviceB.Id]);

            // Ineligible staff only performs A, completely free all day — must NOT keep 09:30 or 10:00 available for [A, B]
            var partial = StaffMember.Create(
                "تک خدمتی",
                $"partial-slot-{Guid.NewGuid():N}",
                $"0912{Random.Shared.Next(1000000, 9999999)}",
                "",
                "Barber",
                3,
                serviceIds: [serviceA.Id]);

            // Also archive any pre-seeded staff interference? No, pre-seeded staff don't have these brand new service IDs!
            var apt = Appointment.Create(
                Guid.NewGuid(),
                eligible.Id,
                serviceA.Id,
                TimeSlot.Create(date, new TimeOnly(10, 0), new TimeOnly(10, 30)),
                200000m);
            apt.Confirm();

            db.AddRange(serviceA, serviceB, eligible, partial, apt);
            await db.SaveChangesAsync();

            serviceAId = serviceA.Id;
            serviceBId = serviceB.Id;
        }

        var response = await _client.GetAsync($"/api/v1/time-slots?date={dateStr}&serviceIds={serviceAId},{serviceBId}");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var slots = (await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions)).GetProperty("data")
            .EnumerateArray()
            .ToDictionary(s => s.GetProperty("time").GetString()!, s => s.GetProperty("available").GetBoolean());

        // 09:00 + 90m = 10:30 -> overlaps 10:00-10:30 => false!
        slots["09:00"].Should().BeFalse();
        // 09:30 + 90m = 11:00 -> overlaps 10:00-10:30 => false!
        slots["09:30"].Should().BeFalse();
        // 10:00 -> busy => false!
        slots["10:00"].Should().BeFalse();
        // 10:30 + 90m = 12:00 -> completely free => true!
        slots["10:30"].Should().BeTrue();
        // 17:30 + 90m = 19:00 (> 18:30 closing) => false!
        slots["17:30"].Should().BeFalse();
    }

    [Fact]
    public async Task StaffAvailabilityComparison_ReturnsSalonScoreCustomerSatisfactionAndConflictFreeSlotsPerStaff()
    {
        var dateStr = FutureDate(16);
        var date = DateOnly.Parse(dateStr);
        Guid serviceAId;
        Guid serviceBId;

        var createServiceA = SalonService.Create("کوتاهی مقایسه", "", 30, 150000m, "Haircut");
        var createServiceB = SalonService.Create("رنگ مقایسه", "", 60, 350000m, "Color");
        serviceAId = createServiceA.Id;
        serviceBId = createServiceB.Id;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.AddRange(createServiceA, createServiceB);
            await db.SaveChangesAsync();
        }

        // Create two eligible staff via POST /api/v1/staff including SalonScore
        var slug1 = $"compare-top-{Guid.NewGuid():N}"[..24];
        var create1Res = await _client.PostAsJsonAsync("/api/v1/staff", new
        {
            name = "مریم امتیاز بالا",
            slug = slug1,
            phone = $"0912{Random.Shared.Next(1000000, 9999999)}",
            bio = "رنگ و کوتاهی",
            role = "Master",
            yearsExperience = 9,
            services = new[] { serviceAId, serviceBId },
            servicePrices = new Dictionary<Guid, decimal> { [serviceAId] = 200000m, [serviceBId] = 400000m },
            salonScore = 96.5m
        });
        create1Res.StatusCode.Should().Be(HttpStatusCode.Created);
        var staff1Id = (await create1Res.Content.ReadFromJsonAsync<JsonElement>(JsonOptions))
            .GetProperty("data").GetProperty("id").GetGuid();

        var slug2 = $"compare-mid-{Guid.NewGuid():N}"[..24];
        var create2Res = await _client.PostAsJsonAsync("/api/v1/staff", new
        {
            name = "زهرا استاندارد",
            slug = slug2,
            phone = $"0912{Random.Shared.Next(1000000, 9999999)}",
            bio = "استایلیست",
            role = "Stylist",
            yearsExperience = 4,
            services = new[] { serviceAId, serviceBId },
            salonScore = 82.0m
        });
        create2Res.StatusCode.Should().Be(HttpStatusCode.Created);
        var staff2Id = (await create2Res.Content.ReadFromJsonAsync<JsonElement>(JsonOptions))
            .GetProperty("data").GetProperty("id").GetGuid();

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            // Give staff1 one 5-star review and one 11:00 appointment
            db.Reviews.Add(Review.Create(Guid.NewGuid(), "هانیه", 5, "بی‌نظیر", staff1Id, "مریم امتیاز بالا", serviceAId));
            var apt = Appointment.Create(
                Guid.NewGuid(), staff1Id, serviceAId,
                TimeSlot.Create(date, new TimeOnly(11, 0), new TimeOnly(11, 30)), 200000m);
            apt.Confirm();
            db.Appointments.Add(apt);
            await db.SaveChangesAsync();
        }

        // Act
        var compRes = await _client.GetAsync($"/api/v1/staff/availability?date={dateStr}&serviceIds={serviceAId},{serviceBId}");
        compRes.StatusCode.Should().Be(HttpStatusCode.OK);

        var items = (await compRes.Content.ReadFromJsonAsync<JsonElement>(JsonOptions))
            .GetProperty("data").EnumerateArray().ToList();

        var staff1Row = items.Single(x => x.GetProperty("staffId").GetGuid() == staff1Id);
        staff1Row.GetProperty("salonScore").GetDecimal().Should().Be(96.5m);
        staff1Row.GetProperty("customerRatingAverage").GetDecimal().Should().Be(5m);
        staff1Row.GetProperty("customerReviewCount").GetInt32().Should().Be(1);
        staff1Row.GetProperty("totalPrice").GetDecimal().Should().Be(600000m); // 200k + 400k custom prices
        staff1Row.GetProperty("totalDurationMinutes").GetInt32().Should().Be(90);

        var staff1Free = staff1Row.GetProperty("availableTimes").EnumerateArray().Select(t => t.GetString()).ToList();
        staff1Free.Should().NotContain("10:00"); // 10:00+90m = 11:30 overlaps 11:00-11:30
        staff1Free.Should().NotContain("11:00");
        staff1Free.Should().Contain("11:30");

        var staff2Row = items.Single(x => x.GetProperty("staffId").GetGuid() == staff2Id);
        staff2Row.GetProperty("salonScore").GetDecimal().Should().Be(82.0m);
        staff2Row.GetProperty("totalPrice").GetDecimal().Should().Be(500000m); // 150k + 350k catalog prices
        var staff2Free = staff2Row.GetProperty("availableTimes").EnumerateArray().Select(t => t.GetString()).ToList();
        staff2Free.Should().Contain("10:00"); // staff2 is free at 10:00 while staff1 is busy!

        // Also check alias endpoint on /api/v1/time-slots/staff-comparison
        var aliasRes = await _client.GetAsync($"/api/v1/time-slots/staff-comparison?date={dateStr}&serviceIds={serviceAId},{serviceBId}");
        aliasRes.StatusCode.Should().Be(HttpStatusCode.OK);
    }
}
