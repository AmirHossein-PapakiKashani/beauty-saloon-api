using BarberSalon.Application.Admin.Services;
using BarberSalon.API.Authentication;
using BarberSalon.Application.Auth.Services;
using BarberSalon.Application.BeautyProfile.Services;
using BarberSalon.Application.Booking.Services;
using BarberSalon.Application.Customers.Services;
using BarberSalon.Application.Loyalty.Services;
using BarberSalon.Application.PlatformAdmin.Services;
using BarberSalon.Application.Portfolio.Services;
using BarberSalon.Application.Reminders.Services;
using BarberSalon.Application.Reviews.Services;
using BarberSalon.Application.SalonServices.Services;
using BarberSalon.Application.Salons.Services;
using BarberSalon.Application.Staff.Interfaces;
using BarberSalon.Application.Staff.Services;
using BarberSalon.Application.StaffPerformance.Services;
using BarberSalon.Application.Waitlist.Services;
using BarberSalon.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace BarberSalon.API;

/// <summary>Registers API-layer composition for the dependency injection container.</summary>
public static class DependencyInjection
{
    public const string CorsPolicyName = "AllowFrontend";

    /// <summary>Adds all application and infrastructure services to the container.</summary>
    public static IServiceCollection AddApiServices(this IServiceCollection services, IConfiguration? configuration = null)
    {
        var configuredOrigins = configuration?.GetSection("Cors:AllowedOrigins").Get<string[]>();
        var defaultOrigins = new[]
        {
            "http://localhost:3000",
            "http://localhost:3500",
            "http://localhost:3001",
            "http://localhost:3150",
            "http://localhost:3010",
            "http://127.0.0.1:3000",
            "http://127.0.0.1:3500",
            "http://127.0.0.1:3150",
            "https://luminous.thetechflow.ir",
            "http://luminous.thetechflow.ir"
        };
        var origins = configuredOrigins is { Length: > 0 } ? configuredOrigins : defaultOrigins;

        services.AddCors(options =>
        {
            options.AddPolicy(CorsPolicyName, policy =>
            {
                policy.WithOrigins(origins)
                    .AllowAnyHeader()
                    .AllowAnyMethod()
                    .AllowCredentials();
            });
        });

        services.AddScoped<AuthService>();
        services.AddScoped<AvailableDaysService>();
        services.AddScoped<BookingService>();
        services.AddScoped<CustomerService>();
        services.AddScoped<LoyaltyService>();
        services.AddScoped<PortfolioService>();
        services.AddScoped<ReminderService>();
        services.AddScoped<DashboardService>();
        services.AddScoped<ReviewService>();
        services.AddScoped<SalonProfileService>();
        services.AddScoped<SalonServiceManager>();
        services.AddScoped<StaffService>();
        services.AddScoped<StaffPerformanceService>();
        services.AddScoped<StaffLeaveService>();
        services.AddScoped<IStaffLeaveService, StaffLeaveService>();
        services.AddScoped<BeautyProfileService>();
        services.AddScoped<UserService>();
        services.AddScoped<WaitlistService>();
        services.AddScoped<PlatformAdminService>();

        services.AddDataProtection();
        services.AddSingleton<ReminderAdminSession>();
        services.AddAuthentication("Bearer")
            .AddScheme<Microsoft.AspNetCore.Authentication.AuthenticationSchemeOptions, BarberSalon.API.Authentication.TokenAuthenticationHandler>("Bearer", null);

        services.AddAuthorization(options =>
        {
            options.AddPolicy(ReminderAdminSession.Policy, policy => policy.RequireClaim(ReminderAdminSession.Claim, "true"));
            options.AddPolicy("AdminOnly", policy => policy.RequireRole(BarberSalon.Domain.Auth.Enums.UserRole.Admin.ToString(), BarberSalon.Domain.Auth.Enums.UserRole.SuperAdmin.ToString()));
            options.AddPolicy("StaffOnly", policy => policy.RequireRole(BarberSalon.Domain.Auth.Enums.UserRole.Staff.ToString()));
            options.AddPolicy("StaffOrAdmin", policy => policy.RequireRole(BarberSalon.Domain.Auth.Enums.UserRole.Staff.ToString(), BarberSalon.Domain.Auth.Enums.UserRole.Admin.ToString(), BarberSalon.Domain.Auth.Enums.UserRole.SuperAdmin.ToString()));
        });

        services.AddInfrastructure(configuration);
        return services;
    }
}