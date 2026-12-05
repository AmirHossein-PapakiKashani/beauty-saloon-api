using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using BarberSalon.API.Common;
using BarberSalon.Application.Auth.DTOs;
using BarberSalon.Application.Reminders.DTOs;
using BarberSalon.Application.Reminders.Interfaces;
using BarberSalon.Domain.Auth.Entities;
using BarberSalon.Domain.Auth.Enums;
using BarberSalon.Domain.Booking.Entities;
using BarberSalon.Domain.Booking.ValueObjects;
using BarberSalon.Domain.SalonServices.Entities;
using BarberSalon.Domain.Staff.Entities;
using BarberSalon.Infrastructure.Persistence;
using BarberSalon.IntegrationTests.Helpers;
using Microsoft.Extensions.DependencyInjection;

namespace BarberSalon.IntegrationTests.Reminders;

public sealed class SendReminderIntegrationTests(BarberSalonWebFactory factory) : IClassFixture<BarberSalonWebFactory>
{
    [Theory]
    [InlineData("send", "sent")]
    [InlineData("dismiss", "dismissed")]
    public async Task ReminderAction_WithVerifiedAdmin_PersistsExpectedStatus(string action, string status)
    {
        var sender = new RecordedSender();
        using var host = factory.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services => services.AddSingleton<IReminderSender>(sender)));
        using var client = host.CreateClient();
        var now = DateTime.UtcNow;
        var admin = User.Create("09127651111", now, UserRole.Admin, "Test admin");
        var customer = User.Create("09127652222", now, fullName: "Test customer");
        var service = SalonService.Create("Reminder service", "", 30, 100, "Haircut");
        var staff = StaffMember.Create("Reminder staff", "reminder-staff", "09127653333", "", "Stylist", 5);
        var appointment = Appointment.Create(customer.Id, staff.Id, service.Id,
            TimeSlot.Create(DateOnly.FromDateTime(now.AddDays(-45)), new(11, 0), new(11, 30)), 100);
        appointment.Confirm();
        appointment.Complete();
        const string otp = "20341";
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.AddRange(admin, customer, service, staff, appointment,
                OtpCode.Create(admin.PhoneNumber, otp, now, TimeSpan.FromMinutes(5)));
            await db.SaveChangesAsync();
        }

        var login = await client.PostAsJsonAsync("/api/v1/auth/verify-otp", new VerifyOtpRequest(admin.PhoneNumber, otp));
        login.EnsureSuccessStatusCode();
        var session = await login.Content.ReadFromJsonAsync<ApiResponse<VerifyOtpResponse>>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session!.Data.Token);
        var before = await client.GetFromJsonAsync<ApiResponse<List<DueReminderDto>>>("/api/v1/reminders/due");
        var reminder = Assert.Single(before!.Data, candidate => candidate.LastAppointmentId == appointment.Id);

        var response = await client.PostAsync($"/api/v1/reminders/{reminder.Id}/{action}", null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        if (action == "send")
            Assert.Equal((customer.PhoneNumber, reminder.Message), Assert.Single(sender.Submissions));
        else
            Assert.Empty(sender.Submissions);

        var after = await client.GetFromJsonAsync<ApiResponse<List<DueReminderDto>>>("/api/v1/reminders/due");
        Assert.Equal(status, Assert.Single(after!.Data, candidate => candidate.Id == reminder.Id).Status);
    }

    private sealed class RecordedSender : IReminderSender
    {
        public List<(string Phone, string Message)> Submissions { get; } = [];

        public Task<bool> SendAsync(string phone, string message, CancellationToken cancellationToken = default)
        {
            Submissions.Add((phone, message));
            return Task.FromResult(true);
        }
    }
}
