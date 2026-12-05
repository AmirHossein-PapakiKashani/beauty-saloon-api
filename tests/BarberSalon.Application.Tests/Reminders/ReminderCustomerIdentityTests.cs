using BarberSalon.Application.Auth.Interfaces;
using BarberSalon.Application.Booking.Interfaces;
using BarberSalon.Application.Common.Interfaces;
using BarberSalon.Application.Customers.Interfaces;
using BarberSalon.Application.Reminders.Interfaces;
using BarberSalon.Application.Reminders.Services;
using BarberSalon.Application.SalonServices.Interfaces;
using BarberSalon.Domain.Booking.Entities;
using BarberSalon.Domain.Booking.ValueObjects;
using BarberSalon.Domain.Customers.Entities;
using BarberSalon.Domain.SalonServices.Entities;
using FluentAssertions;
using NSubstitute;
using Xunit;

namespace BarberSalon.Application.Tests.Reminders;

public sealed class ReminderCustomerIdentityTests
{
    [Fact]
    public async Task GetDueReminders_CombinesLegacyAndLinkedUserVisitsByCustomer()
    {
        var userId = Guid.NewGuid();
        var staffId = Guid.NewGuid();
        var customer = Customer.Create("Linked customer", "09123334455", userId: userId);
        var service = SalonService.Create("Haircut", "", 30, 200000m, "Haircut");
        var day = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-40));
        var legacyVisit = Appointment.Create(customer.Id, staffId, service.Id,
            TimeSlot.Create(day, new TimeOnly(9, 0), new TimeOnly(9, 30)), service.Price);
        var latestVisit = Appointment.Create(userId, staffId, service.Id,
            TimeSlot.Create(day, new TimeOnly(10, 0), new TimeOnly(10, 30)), service.Price);
        legacyVisit.Confirm();
        legacyVisit.Complete();
        latestVisit.Confirm();
        latestVisit.Complete();

        var appointments = Substitute.For<IAppointmentRepository>();
        appointments.GetAllAsync(Arg.Any<CancellationToken>()).Returns([legacyVisit, latestVisit]);
        var customers = Substitute.For<ICustomerRepository>();
        customers.GetAllAsync(Arg.Any<CancellationToken>()).Returns([customer]);
        var services = Substitute.For<ISalonServiceRepository>();
        services.GetAllAsync(Arg.Any<CancellationToken>()).Returns([service]);
        var repository = Substitute.For<IReminderRepository>();
        repository.GetDeliveryStatusesAsync(Arg.Any<string[]>(), Arg.Any<CancellationToken>()).Returns(new Dictionary<string, string>());
        var reminders = new ReminderService(repository, Substitute.For<IUnitOfWork>(),
            appointments, customers, services, Substitute.For<IUserRepository>(), Substitute.For<IReminderSender>());

        var result = await reminders.GetDueRemindersAsync();

        var reminder = result.Should().ContainSingle().Subject;
        reminder.CustomerId.Should().Be(customer.Id);
        reminder.LastAppointmentId.Should().Be(latestVisit.Id);
    }
}
