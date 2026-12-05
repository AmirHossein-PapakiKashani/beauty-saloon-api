using BarberSalon.Application.Auth.Interfaces;
using BarberSalon.Application.Common.Interfaces;
using BarberSalon.Application.Customers.Interfaces;
using BarberSalon.Application.SalonServices.Interfaces;
using BarberSalon.Application.Staff.Interfaces;
using BarberSalon.Application.Waitlist.Interfaces;
using BarberSalon.Application.Waitlist.Services;
using BarberSalon.Domain.Waitlist.Entities;
using FluentAssertions;
using NSubstitute;
using Xunit;

namespace BarberSalon.Application.Tests.Waitlist;

public sealed class WaitlistQueueTests
{
    [Fact]
    public async Task GetAllAsync_OrdersWaitingEntriesByArrivalDespiteStalePositions()
    {
        var staff = Guid.NewGuid();
        var service = Guid.NewGuid();
        var older = WaitlistEntry.Create(Guid.NewGuid(), "First", "09123334455", staff, "Staff", service,
            "Haircut", "2026-12-10", "10:00", 3);
        var newer = WaitlistEntry.Create(Guid.NewGuid(), "Second", "09123334456", staff, "Staff", service,
            "Haircut", "2026-12-10", "10:00", 1);
        var repository = Substitute.For<IWaitlistRepository>();
        repository.GetAllAsync("waiting", staff, null, Arg.Any<CancellationToken>()).Returns([newer, older]);
        var waitlist = new WaitlistService(repository, Substitute.For<IUnitOfWork>(),
            Substitute.For<ICustomerRepository>(), Substitute.For<IStaffRepository>(),
            Substitute.For<ISalonServiceRepository>(), Substitute.For<IUserRepository>());

        var entries = await waitlist.GetAllAsync("waiting", staff);

        entries.Select(entry => (entry.Id, entry.QueuePosition)).Should().Equal((older.Id, 1), (newer.Id, 2));
    }
}
