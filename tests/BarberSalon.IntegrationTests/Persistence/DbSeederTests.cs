using BarberSalon.Domain.Auth.Enums;
using BarberSalon.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BarberSalon.IntegrationTests.Persistence;

public class DbSeederTests
{
    private (IServiceProvider ServiceProvider, AppDbContext Context) CreateTestScope(Dictionary<string, string?>? initialConfig = null)
    {
        var dbName = "SeederTestDb_" + Guid.NewGuid();
        var services = new ServiceCollection();

        var configBuilder = new ConfigurationBuilder();
        if (initialConfig != null)
        {
            configBuilder.AddInMemoryCollection(initialConfig);
        }
        var configuration = configBuilder.Build();
        services.AddSingleton<IConfiguration>(configuration);

        var internalServiceProvider = new ServiceCollection()
            .AddEntityFrameworkInMemoryDatabase()
            .BuildServiceProvider();

        services.AddDbContext<AppDbContext>(options =>
        {
            options.UseInMemoryDatabase(dbName)
                   .UseInternalServiceProvider(internalServiceProvider);
        });

        services.AddLogging();

        var serviceProvider = services.BuildServiceProvider();
        var scope = serviceProvider.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        return (serviceProvider, context);
    }

    [Fact]
    public async Task SeedAsync_DefaultBehavior_SeedsAdminUserAndOtpOnly_LeavesSalonDataEmpty()
    {
        // Arrange
        var (serviceProvider, context) = CreateTestScope();

        // Act
        await DbSeeder.SeedAsync(serviceProvider);

        // Assert: System Admin & OTP are preserved for admin login
        var adminUser = await context.Users.FirstOrDefaultAsync(u => u.PhoneNumber == "09120000000");
        Assert.NotNull(adminUser);
        Assert.Equal(UserRole.Admin, adminUser.Role);

        var adminOtp = await context.OtpCodes.FirstOrDefaultAsync(o => o.PhoneNumber == "09120000000");
        Assert.NotNull(adminOtp);
        Assert.Equal("12345", adminOtp.Code);

        // Assert: Core salon seed data is completely empty (no mock services, staff, appointments, reviews, portfolio, reminders, loyalty)
        Assert.Empty(await context.SalonServices.ToListAsync());
        Assert.Empty(await context.StaffMembers.ToListAsync());
        Assert.Empty(await context.Appointments.ToListAsync());
        Assert.Empty(await context.Reviews.ToListAsync());
        Assert.Empty(await context.PortfolioItems.ToListAsync());
        Assert.Empty(await context.ReminderRules.ToListAsync());
        Assert.Empty(await context.LoyaltyAccounts.ToListAsync());
    }

    [Fact]
    public async Task SeedAsync_WhenSeedDemoDataIsTrue_SeedsDemoSalonData()
    {
        // Arrange
        var config = new Dictionary<string, string?>
        {
            ["SeedDemoData"] = "true"
        };
        var (serviceProvider, context) = CreateTestScope(config);

        // Act
        await DbSeeder.SeedAsync(serviceProvider);

        // Assert: When explicitly enabled, demo data is populated
        Assert.NotEmpty(await context.SalonServices.ToListAsync());
        Assert.NotEmpty(await context.StaffMembers.ToListAsync());
        Assert.Equal(4, await context.Salons.CountAsync());
        Assert.NotEmpty(await context.SalonHours.ToListAsync());
    }

    [Fact]
    public async Task InitializeSchemaAsync_LeavesAllTablesEmpty()
    {
        // Arrange
        var (serviceProvider, context) = CreateTestScope();

        // Act
        await DbSeeder.InitializeSchemaAsync(serviceProvider);

        // Assert: No seed rows in any table
        Assert.Empty(await context.Users.ToListAsync());
        Assert.Empty(await context.Customers.ToListAsync());
        Assert.Empty(await context.OtpCodes.ToListAsync());
        Assert.Empty(await context.SalonServices.ToListAsync());
        Assert.Empty(await context.StaffMembers.ToListAsync());
        Assert.Empty(await context.Appointments.ToListAsync());
        Assert.Empty(await context.Reviews.ToListAsync());
        Assert.Empty(await context.PortfolioItems.ToListAsync());
        Assert.Empty(await context.ReminderRules.ToListAsync());
        Assert.Empty(await context.LoyaltyAccounts.ToListAsync());
    }

    [Fact]
    public void EvolutionSqls_IncludesStaffLeaveRequestReviewColumns()
    {
        var joined = string.Join("\n", DbSeeder.EvolutionSqls);

        Assert.Contains("\"StaffLeaveRequests\"", joined);
        Assert.Contains("ADD COLUMN IF NOT EXISTS \"ReviewedAt\" timestamp with time zone", joined);
        Assert.Contains("ADD COLUMN IF NOT EXISTS \"ReviewedBy\" uuid", joined);
    }
}
