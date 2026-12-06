using BarberSalon.Application.Auth.Interfaces;
using BarberSalon.Application.BeautyProfile.Interfaces;
using BarberSalon.Application.Booking.Interfaces;
using BarberSalon.Application.Common.Interfaces;
using BarberSalon.Application.Customers.Interfaces;
using BarberSalon.Application.Loyalty.Interfaces;
using BarberSalon.Application.Portfolio.Interfaces;
using BarberSalon.Application.Reminders.Interfaces;
using BarberSalon.Application.Reviews.Interfaces;
using BarberSalon.Application.SalonServices.Interfaces;
using BarberSalon.Application.Salons.Interfaces;
using BarberSalon.Application.Staff.Interfaces;
using BarberSalon.Application.Waitlist.Interfaces;
using BarberSalon.Domain.Salons.Repositories;
using BarberSalon.Infrastructure.Auth;
using BarberSalon.Infrastructure.Caching;
using BarberSalon.Infrastructure.ExternalServices;
using BarberSalon.Infrastructure.Persistence;
using BarberSalon.Infrastructure.Persistence.Repositories;
using BarberSalon.Infrastructure.Repositories;
using BarberSalon.Infrastructure.Time;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace BarberSalon.Infrastructure;

/// <summary>Registers infrastructure-layer services with the dependency injection container.</summary>
public static class DependencyInjection
{
    /// <summary>Adds infrastructure-layer implementations to the service collection.</summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration? configuration = null)
    {
        services.AddMemoryCache();
        services.AddSingleton<ISalonCache, MemorySalonCache>();
        services.AddSingleton<IClock, SystemClock>();
        services.AddSingleton<IOtpGenerator, RandomOtpGenerator>();
        services.AddScoped<ISmsService, SmsService>();
        services.AddHttpClient<IReminderSender, IppanelReminderSender>(client => client.Timeout = TimeSpan.FromSeconds(15));

        services.AddDbContext<AppDbContext>((sp, options) =>
        {
            var config = configuration ?? sp.GetService<IConfiguration>();
            var connectionString = config?.GetConnectionString("DefaultConnection")
                ?? "Host=localhost;Port=5432;Database=barber_salon;Username=postgres;Password=postgres;";
            var provider = config?["DatabaseProvider"]
                ?? (connectionString.StartsWith("InMemory", StringComparison.OrdinalIgnoreCase) ? "InMemory" : "PostgreSQL");

            var isInMemory = provider.Equals("InMemory", StringComparison.OrdinalIgnoreCase)
                || connectionString.StartsWith("InMemory", StringComparison.OrdinalIgnoreCase);

            if (isInMemory)
            {
                options.UseInMemoryDatabase("BarberSalonDb");
            }
            else
            {
                // Supports "PostgreSQL", "Postgres", "Npgsql", and default PostgreSQL provider
                options.UseNpgsql(connectionString);
            }
        });

        services.AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<AppDbContext>());
        services.AddScoped<ISalonRepository, SalonRepository>();
        services.AddScoped<ISalonHourRepository, SalonHourRepository>();
        services.AddScoped<ISalonServiceRepository, SalonServiceRepository>();
        services.AddScoped<IStaffRepository, StaffRepository>();
        services.AddScoped<IStaffLeaveRequestRepository, StaffLeaveRequestRepository>();

        services.AddScoped<IAppointmentRepository, AppointmentRepository>();
        services.AddScoped<IOtpCodeRepository, OtpCodeRepository>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<ICustomerRepository, CustomerRepository>();
        services.AddScoped<IReviewRepository, ReviewRepository>();
        services.AddScoped<IWaitlistRepository, WaitlistRepository>();
        services.AddScoped<ILoyaltyRepository, LoyaltyRepository>();
        services.AddScoped<IPortfolioRepository, PortfolioRepository>();
        services.AddScoped<IReminderRepository, ReminderRepository>();
        services.AddScoped<IBeautyProfileRepository, BeautyProfileRepository>();

        return services;
    }
}