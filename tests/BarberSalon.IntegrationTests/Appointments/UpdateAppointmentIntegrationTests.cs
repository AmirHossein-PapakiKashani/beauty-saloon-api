using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BarberSalon.Application.Booking.DTOs;
using BarberSalon.Domain.Auth.Entities;
using BarberSalon.Domain.Customers.Entities;
using BarberSalon.Domain.Booking.Entities;
using BarberSalon.Domain.Booking.ValueObjects;
using BarberSalon.Domain.SalonServices.Entities;
using BarberSalon.Domain.Staff.Entities;
using BarberSalon.Domain.Staff.Enums;
using BarberSalon.Infrastructure.Persistence;
using BarberSalon.IntegrationTests.Helpers;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BarberSalon.IntegrationTests.Appointments;

public sealed class UpdateAppointmentIntegrationTests : IClassFixture<BarberSalonWebFactory>
{
    private readonly BarberSalonWebFactory _factory;
    private readonly HttpClient _client;
    private readonly JsonSerializerOptions _jsonOptions = new() { PropertyNameCaseInsensitive = true };

    public UpdateAppointmentIntegrationTests(BarberSalonWebFactory factory)
    {
        _factory = factory;
        _client = factory.GetClient();
    }

    [Fact]
    public async Task BookingWrites_RejectOverlappingApprovedLeaveAndAllowAdjacentTime()
    {
        var day = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(10));
        var date = day.ToString("yyyy-MM-dd");
        var customer = User.Create("09127654322", DateTime.UtcNow);
        var service = SalonService.Create("Leave test haircut", "", 30, 100000m, "Haircut");
        var staff = StaffMember.Create("Leave test staff", "leave-test-staff", "09127654323", "", "Stylist", 5);
        var leave = StaffLeaveRequest.Create(staff.Id, StaffLeaveType.Hourly,
            day.ToDateTime(new TimeOnly(11, 0), DateTimeKind.Utc),
            day.ToDateTime(new TimeOnly(12, 0), DateTimeKind.Utc));
        leave.Approve();
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.AddRange(customer, service, staff, leave);
            await db.SaveChangesAsync();
        }

        var request = new CreateAppointmentRequest(customer.Id, staff.Id, service.Id, date, "11:30");
        var blockedCreation = await _client.PostAsJsonAsync("/api/v1/appointments", request);
        blockedCreation.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var adjacentCreation = await _client.PostAsJsonAsync("/api/v1/appointments", request with { Time = "10:30" });
        adjacentCreation.StatusCode.Should().Be(HttpStatusCode.Created);
        var body = await adjacentCreation.Content.ReadFromJsonAsync<JsonElement>();
        var id = body.GetProperty("data").GetProperty("appointment").GetProperty("id").GetGuid();

        var blockedUpdate = await _client.PutAsJsonAsync($"/api/v1/appointments/{id}",
            new UpdateAppointmentRequest(staff.Id, service.Id, date, "11:00"));
        blockedUpdate.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var adjacentUpdate = await _client.PutAsJsonAsync($"/api/v1/appointments/{id}",
            new UpdateAppointmentRequest(staff.Id, service.Id, date, "12:00"));
        adjacentUpdate.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Put_UpdateAppointment_UpdatesDetailsAndReturnsOk()
    {
        // Arrange
        Guid appointmentId;
        Guid staffId1;
        Guid staffId2;
        Guid serviceId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            var customer = Customer.Create("Test Customer", "09123334455");
            db.Customers.Add(customer);

            var staff1 = StaffMember.Create("Old Staff", "old-staff", "09121111111", "", "Stylist", 3);
            var staff2 = StaffMember.Create("New Staff", "new-staff", "09122222222", "", "Senior Stylist", 5);
            db.StaffMembers.AddRange(staff1, staff2);

            var service = SalonService.Create("Haircut", "haircut description", 45, 500000m, "haircut");
            db.SalonServices.Add(service);

            var timeSlot = TimeSlot.Create(DateOnly.FromDateTime(DateTime.Today.AddDays(2)), new TimeOnly(10, 0), new TimeOnly(10, 45));
            var appointment = Appointment.Create(customer.Id, staff1.Id, service.Id, timeSlot, 500000m, "Old notes");
            db.Appointments.Add(appointment);

            await db.SaveChangesAsync();

            appointmentId = appointment.Id;
            staffId1 = staff1.Id;
            staffId2 = staff2.Id;
            serviceId = service.Id;
        }

        var newDate = DateOnly.FromDateTime(DateTime.Today.AddDays(3)).ToString("yyyy-MM-dd");
        var updateRequest = new UpdateAppointmentRequest(
            staffId2,
            serviceId,
            newDate,
            "14:00",
            550000m,
            "Updated special request");

        // Act
        var response = await _client.PutAsJsonAsync($"/api/v1/appointments/{appointmentId}", updateRequest);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var content = await response.Content.ReadFromJsonAsync<JsonElement>(_jsonOptions);
        var data = content.GetProperty("data");
        data.GetProperty("staffId").GetString().Should().Be(staffId2.ToString());
        data.GetProperty("date").GetString().Should().Be(newDate);
        data.GetProperty("time").GetString().Should().Be("14:00");
        data.GetProperty("notes").GetString().Should().Be("Updated special request");
    }

    [Fact]
    public async Task Put_UpdateMultiServiceAppointment_RejectsChangingPrimaryServiceWithoutServiceIds_AndPreservesBundleOnReschedule()
    {
        Guid appointmentId;
        Guid staffId;
        Guid service1Id;
        Guid service2Id;
        Guid service3Id;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var customer = User.Create($"0912{Random.Shared.Next(1000000, 9999999)}", DateTime.UtcNow, BarberSalon.Domain.Auth.Enums.UserRole.Customer, "مشتری چندسرویسه");
            var service1 = SalonService.Create("کوتاهی", "", 30, 150000m, "Haircut");
            var service2 = SalonService.Create("رنگ", "", 60, 350000m, "Color");
            var service3 = SalonService.Create("اصلاح", "", 30, 100000m, "Beard");
            var staff = StaffMember.Create("استایلیست", $"multi-{Guid.NewGuid():N}", $"0912{Random.Shared.Next(1000000, 9999999)}", "", "Stylist", 5,
                serviceIds: [service1.Id, service2.Id, service3.Id]);
            var slot = TimeSlot.Create(DateOnly.FromDateTime(DateTime.UtcNow.AddDays(4)), new TimeOnly(10, 0), new TimeOnly(11, 30));
            var appointment = Appointment.Create(
                customer.Id, staff.Id, service1.Id, slot, 500000m,
                additionalServiceIds: [service2.Id],
                bookedServicePrices: [150000m, 350000m]);
            db.AddRange(customer, service1, service2, service3, staff, appointment);
            await db.SaveChangesAsync();

            appointmentId = appointment.Id;
            staffId = staff.Id;
            service1Id = service1.Id;
            service2Id = service2.Id;
            service3Id = service3.Id;
        }

        var dateStr = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(4)).ToString("yyyy-MM-dd");

        // Changing primary service without full serviceIds must be rejected
        var invalidRes = await _client.PutAsJsonAsync($"/api/v1/appointments/{appointmentId}",
            new UpdateAppointmentRequest(staffId, service3Id, dateStr, "12:00"));
        invalidRes.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // Rescheduling while keeping primary service preserves both services, combined price and 90m duration
        var validRes = await _client.PutAsJsonAsync($"/api/v1/appointments/{appointmentId}",
            new UpdateAppointmentRequest(staffId, service1Id, dateStr, "12:00"));
        validRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var updated = (await validRes.Content.ReadFromJsonAsync<JsonElement>(_jsonOptions)).GetProperty("data");
        updated.GetProperty("price").GetDecimal().Should().Be(500000m);
        updated.GetProperty("serviceName").GetString().Should().Be("کوتاهی + رنگ");
        updated.GetProperty("serviceIds").EnumerateArray().Select(x => x.GetGuid()).Should().Equal(service1Id, service2Id);

        using (var verifyScope = _factory.Services.CreateScope())
        {
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<AppDbContext>();
            var saved = await verifyDb.Appointments.FindAsync(appointmentId);
            saved.Should().NotBeNull();
            saved!.TimeSlot.StartTime.Should().Be(new TimeOnly(12, 0));
            saved.TimeSlot.EndTime.Should().Be(new TimeOnly(13, 30));
        }

        // Updating with explicit ServiceIds updates services, price and total duration cleanly
        var explicitRes = await _client.PutAsJsonAsync($"/api/v1/appointments/{appointmentId}",
            new UpdateAppointmentRequest(staffId, service3Id, dateStr, "14:00", ServiceIds: [service3Id, service1Id]));
        explicitRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var explicitUpdated = (await explicitRes.Content.ReadFromJsonAsync<JsonElement>(_jsonOptions)).GetProperty("data");
        explicitUpdated.GetProperty("price").GetDecimal().Should().Be(250000m);
        explicitUpdated.GetProperty("serviceIds").EnumerateArray().Select(x => x.GetGuid()).Should().Equal(service3Id, service1Id);
    }
}
