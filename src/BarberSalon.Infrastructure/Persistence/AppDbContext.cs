using BarberSalon.Application.Common.Interfaces;
using BarberSalon.Application.Common.Exceptions;
using BarberSalon.Application.Salons.Interfaces;
using Npgsql;
using BarberSalon.Domain.Auth.Entities;
using BarberSalon.Domain.BeautyProfile.Entities;
using BarberSalon.Domain.Booking.Entities;
using BarberSalon.Domain.Customers.Entities;
using BarberSalon.Domain.Loyalty.Entities;
using BarberSalon.Domain.Portfolio.Entities;
using BarberSalon.Domain.Reminders.Entities;
using BarberSalon.Domain.Reviews.Entities;
using BarberSalon.Domain.SalonServices.Entities;
using BarberSalon.Domain.Salons.Entities;
using BarberSalon.Domain.Staff.Entities;
using BarberSalon.Domain.Waitlist.Entities;
using Microsoft.EntityFrameworkCore;

namespace BarberSalon.Infrastructure.Persistence;

/// <summary>
/// Application database context for EF Core.
/// </summary>
public class AppDbContext : DbContext, IUnitOfWork
{
    private readonly ISalonCache? _salonCache;

    public AppDbContext(DbContextOptions<AppDbContext> options, ISalonCache? salonCache = null) : base(options)
    {
        _salonCache = salonCache;
    }

    /// <summary>Appointments table.</summary>
    public DbSet<Appointment> Appointments => Set<Appointment>();

    /// <summary>Customers table.</summary>
    public DbSet<Customer> Customers => Set<Customer>();

    /// <summary>OTP codes table.</summary>
    public DbSet<OtpCode> OtpCodes => Set<OtpCode>();

    /// <summary>Users table.</summary>
    public DbSet<User> Users => Set<User>();

    /// <summary>Salon services table.</summary>
    public DbSet<SalonService> SalonServices => Set<SalonService>();

    /// <summary>Salons table.</summary>
    public DbSet<Salon> Salons => Set<Salon>();

    /// <summary>Salon operating hours table.</summary>
    public DbSet<SalonHour> SalonHours => Set<SalonHour>();

    /// <summary>Staff members table.</summary>
    public DbSet<StaffMember> StaffMembers => Set<StaffMember>();

    /// <summary>Staff leave requests table.</summary>
    public DbSet<StaffLeaveRequest> StaffLeaveRequests => Set<StaffLeaveRequest>();


    /// <summary>Reviews table.</summary>
    public DbSet<Review> Reviews => Set<Review>();

    /// <summary>Waitlist table.</summary>
    public DbSet<WaitlistEntry> WaitlistEntries => Set<WaitlistEntry>();

    /// <summary>Loyalty accounts table.</summary>
    public DbSet<LoyaltyAccount> LoyaltyAccounts => Set<LoyaltyAccount>();

    /// <summary>Loyalty transactions table.</summary>
    public DbSet<LoyaltyTransaction> LoyaltyTransactions => Set<LoyaltyTransaction>();

    /// <summary>Referrals table.</summary>
    public DbSet<Referral> Referrals => Set<Referral>();

    /// <summary>Portfolio items table.</summary>
    public DbSet<PortfolioItem> PortfolioItems => Set<PortfolioItem>();

    /// <summary>Reminder rules table.</summary>
    public DbSet<ReminderRule> ReminderRules => Set<ReminderRule>();

    /// <summary>Reminder delivery states table.</summary>
    public DbSet<ReminderDelivery> ReminderDeliveries => Set<ReminderDelivery>();

    /// <summary>Beauty profiles table.</summary>
    public DbSet<CustomerBeautyProfile> BeautyProfiles => Set<CustomerBeautyProfile>();

    /// <summary>Beauty history entries table.</summary>
    public DbSet<BeautyHistoryEntry> BeautyHistoryEntries => Set<BeautyHistoryEntry>();

    /// <inheritdoc/>
    public override async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        var hasSalonChanges = _salonCache != null && ChangeTracker.Entries()
            .Any(e => (e.Entity is Salon || e.Entity is SalonHour)
                && e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted);

        try
        {
            var result = await base.SaveChangesAsync(cancellationToken);
            if (hasSalonChanges)
            {
                _salonCache!.InvalidateAll();
            }
            return result;
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ValidationException("The record changed while the request was being processed. Refresh and try again.");
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { ConstraintName: "appointment_no_overlap" })
        {
            throw new ValidationException("The selected time slot is already booked for this staff member.");
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "IX_SalonServices_Name" })
        {
            throw new ValidationException("A salon service with this name already exists.");
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "IX_LoyaltyAccounts_CustomerId" })
        {
            throw new ValidationException("The loyalty account was created concurrently. Refresh and try again.");
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "PK_ReminderDeliveries" })
        {
            throw new ValidationException("This reminder is already being processed.");
        }
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
    }
}
