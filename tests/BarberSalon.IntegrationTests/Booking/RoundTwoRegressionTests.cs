using BarberSalon.Application.Booking.DTOs;
using BarberSalon.Application.Booking.Services;
using BarberSalon.Application.Common.Exceptions;
using BarberSalon.Application.Common.Interfaces;
using BarberSalon.Application.Loyalty.Services;
using BarberSalon.Application.Reminders.Services;
using BarberSalon.Application.Reminders.Interfaces;
using BarberSalon.Application.Reviews.DTOs;
using BarberSalon.Application.Reviews.Services;
using BarberSalon.Application.SalonServices.DTOs;
using BarberSalon.Application.SalonServices.Services;
using BarberSalon.Application.Staff.DTOs;
using BarberSalon.Application.Staff.Services;
using BarberSalon.Domain.Auth.Entities;
using BarberSalon.Domain.Booking.Entities;
using BarberSalon.Domain.Booking.ValueObjects;
using BarberSalon.Domain.Customers.Entities;
using BarberSalon.Domain.Loyalty.Entities;
using BarberSalon.Domain.SalonServices.Entities;
using BarberSalon.Domain.Staff.Entities;
using BarberSalon.Infrastructure.Persistence;
using BarberSalon.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;

namespace BarberSalon.IntegrationTests.Booking;

public sealed class RoundTwoRegressionTests : IAsyncLifetime
{
    private static readonly DateTime Now = new(2026, 12, 4, 14, 0, 0, DateTimeKind.Utc);
    private static readonly DateOnly Today = DateOnly.FromDateTime(Now);
    private static readonly DateOnly Tomorrow = Today.AddDays(1);
    private readonly string _database = "barber_round2_" + Guid.NewGuid().ToString("N");
    private readonly User _user = User.Create("09127654401", Now, fullName: "Test user");
    private readonly StaffMember _staff = StaffMember.Create("Test stylist", "test-stylist", "09127654411", "", "Stylist", 5);
    private readonly SalonService _basic = SalonService.Create("Haircut", "", 30, 100m, "Haircut");
    private readonly SalonService _extra = SalonService.Create("Styling", "", 30, 100m, "Haircut");
    private Customer _profile = null!;

    public async Task InitializeAsync()
    {
        await using var db = Open();
        await db.Database.EnsureCreatedAsync();
        Assert.DoesNotContain(await DbSeeder.ExecuteEvolutionStatementsAsync(db), line => line.StartsWith("FAIL:"));
        _profile = Customer.Create("Test customer", _user.PhoneNumber, userId: _user.Id);
        db.AddRange(_user, _profile, _staff, _basic, _extra);
        await db.SaveChangesAsync();
    }

    public async Task DisposeAsync()
    {
        await using var db = Open();
        await db.Database.EnsureDeletedAsync();
    }

    [Fact]
    public async Task B06_ShiftAppliesToAvailabilityBookingAndRescheduling()
    {
        await using var db = Open();
        var limited = StaffMember.Create("Limited", "limited", "09127654412", "", "Stylist", 5,
            workingHoursJson: """{"Saturday":{"start":"13:00","end":"17:00"}}""");
        db.Add(limited);
        await db.SaveChangesAsync();
        var booking = Booking(db);
        var slots = await booking.GetAvailableTimeSlotsAsync(Tomorrow, limited.Id);

        Assert.Contains(slots, slot => slot is { Time: "13:00", Available: true });
        Assert.DoesNotContain(slots, slot => slot is { Time: "09:00", Available: true });
        Assert.DoesNotContain(slots, slot => slot is { Time: "17:00", Available: true });
        await Assert.ThrowsAsync<ValidationException>(() => booking.CreateAppointmentAsync(
            Request(Tomorrow, "09:00") with { StaffId = limited.Id }));
        var created = await booking.CreateAppointmentAsync(Request(Tomorrow, "14:00"));
        await Assert.ThrowsAsync<ValidationException>(() => booking.UpdateAppointmentAsync(
            created.Appointment.Id, new(limited.Id, _basic.Id, Tomorrow.ToString("yyyy-MM-dd"), "09:00")));
    }

    [Fact]
    public async Task B07_ElapsedTimesCannotBeListedBookedOrRescheduled()
    {
        await using var db = Open();
        var booking = Booking(db);
        var slots = await booking.GetAvailableTimeSlotsAsync(Today, _staff.Id);
        Assert.DoesNotContain(slots, slot => slot is { Time: "16:00", Available: true });
        Assert.Contains(slots, slot => slot is { Time: "18:00", Available: true });
        await Assert.ThrowsAsync<ValidationException>(() => booking.CreateAppointmentAsync(Request(Today, "16:00")));
        var created = await booking.CreateAppointmentAsync(Request(Tomorrow, "11:00"));
        await Assert.ThrowsAsync<ValidationException>(() => booking.UpdateAppointmentAsync(
            created.Appointment.Id, new(_staff.Id, _basic.Id, Today.AddDays(-1).ToString("yyyy-MM-dd"), "11:00")));
    }

    [Fact]
    public async Task B08_MultiDayDurationCannotWrapAroundMidnight()
    {
        await using var db = Open();
        var longServices = Enumerable.Range(1, 3)
            .Select(index => SalonService.Create($"Long {index}", "", 480, 1m, "Haircut")).ToArray();
        db.AddRange(longServices);
        await db.SaveChangesAsync();

        var booking = Booking(db);
        Assert.DoesNotContain(await booking.GetAvailableTimeSlotsAsync(Tomorrow, _staff.Id, 1470), slot => slot.Available);
        await Assert.ThrowsAsync<ValidationException>(() => booking.CreateAppointmentAsync(Request(Tomorrow, "09:00") with
        {
            ServiceIds = longServices.Select(service => service.Id).Append(_basic.Id).ToArray()
        }));
        Assert.Empty(await db.Appointments.ToListAsync());
    }

    [PostgresFact]
    public async Task B09_ConcurrentOverlappingBookingsSaveOnlyOneAppointment()
    {
        var gate = new ConcurrentBookingGate();
        await using var first = Open(gate);
        await using var second = Open(gate);
        var results = await Task.WhenAll(Attempt(first, "14:00"), Attempt(second, "14:15"))
            .WaitAsync(TimeSpan.FromSeconds(15));
        Assert.Single(results, saved => saved);
        await using var check = Open();
        Assert.Equal(1, await check.Appointments.CountAsync());

        async Task<bool> Attempt(AppDbContext db, string time)
        {
            try
            {
                await Booking(db).CreateAppointmentAsync(Request(Tomorrow, time));
                return true;
            }
            catch (ValidationException)
            {
                return false;
            }
        }
    }

    [PostgresFact]
    public async Task B09_SchemaEvolutionCanUpgradeExistingDataWithTwoInstances()
    {
        await using var first = Open();
        await using var second = Open();
        await first.Database.ExecuteSqlRawAsync("""
            DROP TRIGGER appointment_no_overlap ON "Appointments";
            DROP FUNCTION guard_appointment_overlap();
            ALTER TABLE "Appointments" DROP COLUMN "BookedServicePrices";
            DROP TABLE "ReminderDeliveries";
            """);

        var logs = await Task.WhenAll(DbSeeder.ExecuteEvolutionStatementsAsync(first),
            DbSeeder.ExecuteEvolutionStatementsAsync(second));
        Assert.All(logs, log => Assert.DoesNotContain(log, line => line.StartsWith("FAIL:")));

        var saved = await Booking(first).CreateAppointmentAsync(Request(Tomorrow, "14:00"));
        Assert.Equal(saved.Appointment.Id, (await second.Appointments.AsNoTracking().SingleAsync()).Id);
    }

    [Fact]
    public async Task B10_CompletionAppliesEachServicesCommission()
    {
        await using var db = Open();
        var staff = await db.StaffMembers.SingleAsync();
        staff.SetCommissionRates(10m, new() { [_extra.Id] = 60m });
        await db.SaveChangesAsync();
        var booking = Booking(db);
        var result = await booking.CreateAppointmentAsync(Request(Tomorrow, "11:00") with
        {
            ServiceIds = [_basic.Id, _extra.Id]
        });

        var catalog = new SalonServiceManager(new SalonServiceRepository(db), db);
        await catalog.UpdateAsync(_extra.Id, new UpdateSalonServiceRequest(_extra.Name, "", 30, 300m, "Haircut"));
        await booking.UpdateStatusAsync(result.Appointment.Id, "confirmed");
        await booking.UpdateStatusAsync(result.Appointment.Id, "completed");
        Assert.Equal(70m, (await db.Appointments.AsNoTracking().SingleAsync()).CommissionEarned);
    }

    [Fact]
    public async Task B11_RejectedDebitLeavesBalanceAndLedgerIntact()
    {
        await using var db = Open();
        var account = LoyaltyAccount.Create(_profile.Id);
        account.AddPoints(30);
        db.Add(account);
        await db.SaveChangesAsync();

        var loyalty = new LoyaltyService(new LoyaltyRepository(db), new CustomerRepository(db), db);
        await Assert.ThrowsAsync<ValidationException>(() => loyalty.AdjustPointsAsync(_profile.Id, -40, "Test debit"));
        Assert.Equal(30, (await db.LoyaltyAccounts.AsNoTracking().SingleAsync()).PointsBalance);
        Assert.Empty(await db.LoyaltyTransactions.ToListAsync());
    }

    [Fact]
    public async Task B12_CompletionCreditsLinkedCustomerExactlyOnce()
    {
        await using var db = Open();
        var booking = Booking(db);
        var result = await booking.CreateAppointmentAsync(Request(Tomorrow, "11:00"));
        await booking.UpdateStatusAsync(result.Appointment.Id, "confirmed");

        await booking.UpdateStatusAsync(result.Appointment.Id, "completed");
        await Assert.ThrowsAsync<ValidationException>(() => booking.UpdateStatusAsync(result.Appointment.Id, "completed"));

        var account = await db.LoyaltyAccounts.AsNoTracking().SingleAsync();
        var transaction = await db.LoyaltyTransactions.AsNoTracking().SingleAsync();
        Assert.Equal(_profile.Id, account.CustomerId);
        Assert.Equal(_profile.Id, transaction.CustomerId);
        Assert.Equal("earned", transaction.Type);
        Assert.True(account.PointsBalance > 0);
        Assert.Equal(account.PointsBalance, transaction.Points);

        var loyalty = new LoyaltyService(new LoyaltyRepository(db), new CustomerRepository(db), db);
        Assert.Equal(1, (await loyalty.GetOrCreateAccountAsync(_user.Id)).PointsBalance);
        Assert.Equal(transaction.Id, Assert.Single(await loyalty.GetTransactionsByCustomerIdAsync(_user.Id)).Id);
        Assert.Equal(1, await db.LoyaltyAccounts.CountAsync());
    }

    [PostgresFact]
    public async Task B12_ConcurrentCompletionCreditsOnlyOneTransaction()
    {
        await using var setup = Open();
        var booking = Booking(setup);
        var created = await booking.CreateAppointmentAsync(Request(Tomorrow, "11:00"));
        await booking.UpdateStatusAsync(created.Appointment.Id, "confirmed");

        var gate = new ConcurrentBookingGate(EntityState.Modified);
        await using var first = Open(gate);
        await using var second = Open(gate);
        var attempts = await Task.WhenAll(Complete(first), Complete(second)).WaitAsync(TimeSpan.FromSeconds(15));
        Assert.Single(attempts, saved => saved);
        Assert.Equal(1, (await setup.LoyaltyAccounts.AsNoTracking().SingleAsync()).PointsBalance);
        Assert.Equal(1, (await setup.LoyaltyTransactions.AsNoTracking().SingleAsync()).Points);

        async Task<bool> Complete(AppDbContext context)
        {
            try
            {
                await Booking(context).UpdateStatusAsync(created.Appointment.Id, "completed");
                return true;
            }
            catch (ValidationException)
            {
                return false;
            }
        }
    }

    [Fact]
    public async Task B13_UnknownReminderCannotBeReportedSent()
    {
        await using var db = Open();
        Assert.False(await Reminders(db).SendReminderAsync("rem_unknown"));
    }

    [Theory]
    [InlineData(true, "sent")]
    [InlineData(false, "failed")]
    public async Task B13_RecordsGatewayResultAndDoesNotResendAcceptedMessage(bool accepted, string status)
    {
        await using var db = Open();
        await AddVisit(db, _user.Id, DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-45)), completed: true);
        var sender = new RecordedSender { Accept = accepted };
        var reminders = Reminders(db, sender);
        var due = Assert.Single(await reminders.GetDueRemindersAsync());

        Assert.Equal(accepted, await reminders.SendReminderAsync(due.Id));
        Assert.Equal((_profile.PhoneNumber, due.Message), Assert.Single(sender.Submissions));

        await using var fresh = Open();
        Assert.Equal(status, Assert.Single(await Reminders(fresh).GetDueRemindersAsync()).Status);
        if (accepted)
        {
            Assert.False(await Reminders(fresh, sender).SendReminderAsync(due.Id));
            Assert.Single(sender.Submissions);
        }
    }

    [Fact]
    public async Task B14_DismissalEndsWhenCustomerVisitsAgain()
    {
        await using var db = Open();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        await AddVisit(db, _user.Id, today.AddDays(-85), completed: true);
        var previous = Assert.Single(await Reminders(db).GetDueRemindersAsync());
        Assert.True(await Reminders(db).DismissReminderAsync(previous.Id));

        await using var later = Open();
        Assert.Equal("dismissed", Assert.Single(await Reminders(later).GetDueRemindersAsync()).Status);
        var newVisit = await AddVisit(later, _profile.Id, today.AddDays(-45), completed: true);
        var next = Assert.Single(await Reminders(later).GetDueRemindersAsync());
        Assert.Equal(newVisit.Id, next.LastAppointmentId);
        Assert.Equal("pending", next.Status);
    }

    [Fact]
    public async Task B15_PendingAppointmentCannotBeReviewed()
    {
        await using var db = Open();
        var appointment = await AddVisit(db, _user.Id, Tomorrow);
        var review = new ReviewService(new ReviewRepository(db), db, new CustomerRepository(db),
            new StaffRepository(db), new SalonServiceRepository(db), new UserRepository(db), new AppointmentRepository(db));
        await Assert.ThrowsAsync<ValidationException>(() => review.CreateAsync(
            new CreateReviewRequest(_user.Id, _user.FullName, 4, "Test", AppointmentId: appointment.Id)));
        Assert.Empty(await db.Reviews.ToListAsync());
    }

    [Fact]
    public async Task B16_UpdatingServiceToAnExistingNameReturnsValidation()
    {
        await using var db = Open();
        var services = new SalonServiceManager(new SalonServiceRepository(db), db);
        await Assert.ThrowsAsync<ValidationException>(() => services.UpdateAsync(_extra.Id,
            new UpdateSalonServiceRequest(_basic.Name, "", 30, 100m, "Haircut")));
        Assert.Equal(_extra.Name, (await db.SalonServices.AsNoTracking().SingleAsync(s => s.Id == _extra.Id)).Name);
    }

    [Fact]
    public async Task B17_BothLinkedIdentitiesReturnCompleteAppointmentHistory()
    {
        await using var db = Open();
        var old = await AddVisit(db, _profile.Id, Today.AddDays(-1));
        var recent = await AddVisit(db, _user.Id, Tomorrow);
        var booking = Booking(db);

        var byUser = await booking.GetAppointmentsByCustomerIdAsync(_user.Id);
        var byProfile = await booking.GetAppointmentsByCustomerIdAsync(_profile.Id);
        Assert.Equal(new[] { recent.Id, old.Id }, byUser.Select(appointment => appointment.Id));
        Assert.Equal(new[] { recent.Id, old.Id }, byProfile.Select(appointment => appointment.Id));
    }

    [Fact]
    public async Task B18_OmittedCommissionSurvivesProfileEditAndExplicitZeroClearsIt()
    {
        await using var db = Open();
        var member = await db.StaffMembers.SingleAsync();
        member.SetCommissionRates(25m, new() { [_basic.Id] = 35m });
        await db.SaveChangesAsync();

        var service = new StaffService(new StaffRepository(db), db);
        var request = new UpdateStaffRequest(member.FullName, member.Slug, member.PhoneNumber, "New bio", member.Role, member.YearsExperience);
        await service.UpdateAsync(member.Id, request);
        var afterEdit = await db.StaffMembers.AsNoTracking().SingleAsync();
        Assert.Equal(25m, afterEdit.DefaultCommissionRate);
        Assert.Equal(35m, afterEdit.ServiceCommissionRates[_basic.Id]);

        await service.UpdateAsync(member.Id, request with { DefaultCommissionRate = 0, ServiceCommissionRates = new() });
        var afterClear = await db.StaffMembers.AsNoTracking().SingleAsync();
        Assert.Equal(0m, afterClear.DefaultCommissionRate);
        Assert.Empty(afterClear.ServiceCommissionRates);
    }

    private static string? PostgresConnection => Environment.GetEnvironmentVariable("BARBER_TEST_POSTGRES");

    private AppDbContext Open(params IInterceptor[] interceptors)
    {
        var builder = new DbContextOptionsBuilder<AppDbContext>();
        if (PostgresConnection is { Length: > 0 } connection)
        {
            builder.UseNpgsql(new NpgsqlConnectionStringBuilder(connection) { Database = _database }.ConnectionString);
        }
        else
        {
            builder.UseInMemoryDatabase(_database);
        }
        return new AppDbContext(builder.AddInterceptors(interceptors).Options);
    }

    private static BookingService Booking(AppDbContext db) => new(
        new AppointmentRepository(db), new StaffRepository(db), new SalonServiceRepository(db),
        new UserRepository(db), db, new TestClock(), new StaffLeaveRequestRepository(db),
        new CustomerRepository(db), new LoyaltyService(new LoyaltyRepository(db), new CustomerRepository(db), db));

    private static ReminderService Reminders(AppDbContext db, IReminderSender? sender = null) => new(
        new ReminderRepository(db), db, new AppointmentRepository(db), new CustomerRepository(db),
        new SalonServiceRepository(db), new UserRepository(db), sender ?? new RecordedSender());

    private CreateAppointmentRequest Request(DateOnly date, string time) =>
        new(_user.Id, _staff.Id, _basic.Id, date.ToString("yyyy-MM-dd"), time);

    private async Task<Appointment> AddVisit(AppDbContext db, Guid customerId, DateOnly date, bool completed = false)
    {
        var appointment = Appointment.Create(customerId, _staff.Id, _basic.Id,
            TimeSlot.Create(date, new TimeOnly(11, 0), new TimeOnly(11, 30)), 100m);
        if (completed)
        {
            appointment.Confirm();
            appointment.Complete();
        }
        db.Appointments.Add(appointment);
        await db.SaveChangesAsync();
        return appointment;
    }

    private sealed class RecordedSender : IReminderSender
    {
        public List<(string Phone, string Message)> Submissions { get; } = [];
        public bool Accept { get; init; } = true;

        public Task<bool> SendAsync(string phone, string message, CancellationToken cancellationToken = default)
        {
            Submissions.Add((phone, message));
            return Task.FromResult(Accept);
        }
    }

    private sealed class TestClock : IClock
    {
        public DateTime UtcNow => Now;
    }

    private sealed class PostgresFactAttribute : FactAttribute
    {
        public PostgresFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(PostgresConnection))
                Skip = "Set BARBER_TEST_POSTGRES to a dedicated PostgreSQL test server.";
        }
    }

    private sealed class ConcurrentBookingGate(EntityState state = EntityState.Added) : SaveChangesInterceptor
    {
        private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _waiting;

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (eventData.Context!.ChangeTracker.Entries<Appointment>().Any(entry => entry.State == state))
            {
                if (Interlocked.Increment(ref _waiting) == 2)
                    _release.TrySetResult();
                await _release.Task.WaitAsync(TimeSpan.FromSeconds(8), cancellationToken);
            }
            return result;
        }
    }
}
