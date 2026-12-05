using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BarberSalon.Application.Reminders.DTOs;
using BarberSalon.Domain.Auth.Entities;
using BarberSalon.Domain.Booking.Entities;
using BarberSalon.Domain.Booking.ValueObjects;
using BarberSalon.Domain.SalonServices.Entities;
using BarberSalon.Domain.Staff.Entities;
using BarberSalon.Infrastructure.Persistence;
using BarberSalon.IntegrationTests.Helpers;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BarberSalon.IntegrationTests.Reminders;

public class DueRemindersIntegrationTests : IClassFixture<BarberSalonWebFactory>
{
    private readonly HttpClient _client;
    private readonly BarberSalonWebFactory _factory;
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    public DueRemindersIntegrationTests(BarberSalonWebFactory factory)
    {
        _factory = factory;
        _client = factory.GetClient();
    }

    [Fact]
    public async Task GetDueReminders_IncludesCompletedAppointmentForUserWithoutCustomerProfile()
    {
        var user = User.Create("09127654327", DateTime.UtcNow, fullName: "Online customer");
        var service = SalonService.Create("Reminder haircut", "", 30, 200000m, "Haircut");
        var staff = StaffMember.Create("Reminder staff", "reminder-audit", "09127654328", "", "Stylist", 5);
        var day = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-40));
        var visit = Appointment.Create(user.Id, staff.Id, service.Id,
            TimeSlot.Create(day, new TimeOnly(10, 0), new TimeOnly(10, 30)), service.Price);
        visit.Confirm();
        visit.Complete();
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.AddRange(user, service, staff, visit);
            await db.SaveChangesAsync();
        }

        var result = await _client.GetFromJsonAsync<ApiResponseEnvelope<List<DueReminderDto>>>(
            "/api/v1/reminders/due", JsonOptions);

        var reminder = result!.Data.Should().ContainSingle(entry => entry.LastAppointmentId == visit.Id).Subject;
        reminder.CustomerId.Should().Be(user.Id);
        reminder.CustomerName.Should().Be(user.FullName);
        reminder.CustomerPhone.Should().Be(user.PhoneNumber);
    }

    [Fact]
    public async Task GetDueReminders_Returns200WithList()
    {
        var response = await _client.GetAsync("/api/v1/reminders/due");
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var envelope = await response.Content.ReadFromJsonAsync<ApiResponseEnvelope<List<DueReminderDto>>>(JsonOptions);
        envelope.Should().NotBeNull();
        envelope!.Success.Should().BeTrue();
        envelope.Data.Should().NotBeNull();
    }

    [Fact]
    public async Task SendAndDismissReminder_RequireAuthentication()
    {
        var testReminderId = "rem_test_123";

        // Send
        var sendRes = await _client.PostAsync($"/api/v1/reminders/{testReminderId}/send", null);
        sendRes.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        // Dismiss
        var dismissRes = await _client.PostAsync($"/api/v1/reminders/{testReminderId}/dismiss", null);
        dismissRes.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    private sealed record ApiResponseEnvelope<T>(T Data, bool Success, string Message);
}
