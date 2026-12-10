using BarberSalon.Domain.Auth.Entities;
using BarberSalon.Domain.Auth.Enums;
using BarberSalon.Domain.Booking.Entities;
using BarberSalon.Domain.Booking.ValueObjects;
using BarberSalon.Domain.Customers.Entities;
using BarberSalon.Domain.Loyalty.Entities;
using BarberSalon.Domain.Portfolio.Entities;
using BarberSalon.Domain.Reminders.Entities;
using BarberSalon.Domain.Reviews.Entities;
using BarberSalon.Domain.SalonServices.Entities;
using BarberSalon.Domain.Salons.Entities;
using BarberSalon.Domain.Staff.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace BarberSalon.Infrastructure.Persistence;

/// <summary>
/// Seeds essential salon data into the database if the database is newly initialized or empty.
/// </summary>
public static class DbSeeder
{
    public static readonly string[] EvolutionSqls = new[]
    {
        """
        ALTER TABLE "Appointments" ADD COLUMN IF NOT EXISTS "BookedServicePrices" numeric[] NOT NULL DEFAULT '{}';
        """,
        """
        CREATE TABLE IF NOT EXISTS "ReminderDeliveries" (
            "Id" varchar(110) NOT NULL CONSTRAINT "PK_ReminderDeliveries" PRIMARY KEY,
            "Status" varchar(12) NOT NULL
        );
        """,
        """
        CREATE OR REPLACE FUNCTION guard_appointment_overlap() RETURNS trigger
        LANGUAGE plpgsql AS $$
        BEGIN
            IF NEW."Status" IN ('Cancelled', 'NoShow') THEN
                RETURN NEW;
            END IF;

            IF TG_OP = 'UPDATE' THEN
                IF OLD."Status" NOT IN ('Cancelled', 'NoShow') AND
                    (OLD."StaffId", OLD."Date", OLD."StartTime", OLD."EndTime") =
                    (NEW."StaffId", NEW."Date", NEW."StartTime", NEW."EndTime") THEN
                    RETURN NEW;
                END IF;
            END IF;

            PERFORM pg_advisory_xact_lock(hashtextextended(NEW."StaffId"::text || ':' || (NEW."Date" - DATE '2000-01-01')::text, 0));
            IF EXISTS (
                SELECT 1 FROM "Appointments" a
                WHERE a."StaffId" = NEW."StaffId" AND a."Date" = NEW."Date"
                  AND a."Id" <> NEW."Id" AND a."Status" NOT IN ('Cancelled', 'NoShow')
                  AND a."StartTime" < NEW."EndTime" AND NEW."StartTime" < a."EndTime"
            ) THEN
                RAISE EXCEPTION 'The selected time slot is already booked for this staff member.'
                    USING ERRCODE = '23P01', CONSTRAINT = 'appointment_no_overlap';
            END IF;
            RETURN NEW;
        END;
        $$;

        CREATE OR REPLACE TRIGGER appointment_no_overlap
        BEFORE INSERT OR UPDATE OF "StaffId", "Date", "StartTime", "EndTime", "Status" ON "Appointments"
        FOR EACH ROW EXECUTE FUNCTION guard_appointment_overlap();
        """,
        @"CREATE UNIQUE INDEX IF NOT EXISTS ""IX_Users_PhoneNumber"" ON ""Users"" (""PhoneNumber"");",
        @"ALTER TABLE IF EXISTS ""Users"" ADD COLUMN IF NOT EXISTS ""LastActiveAt"" timestamp with time zone;",
        @"ALTER TABLE IF EXISTS ""StaffMembers"" ADD COLUMN IF NOT EXISTS ""ServicePrices"" text;",
        @"ALTER TABLE IF EXISTS ""StaffMembers"" ADD COLUMN IF NOT EXISTS ""AvatarUrl"" character varying(500);",
        @"ALTER TABLE IF EXISTS ""StaffMembers"" ADD COLUMN IF NOT EXISTS ""DefaultCommissionRate"" numeric(5,2) DEFAULT 0 NOT NULL;",
        @"ALTER TABLE IF EXISTS ""StaffMembers"" ADD COLUMN IF NOT EXISTS ""ServiceCommissionRates"" text;",
        @"ALTER TABLE IF EXISTS ""StaffMembers"" ADD COLUMN IF NOT EXISTS ""UserId"" uuid;",
        @"UPDATE ""StaffMembers"" SET ""ServicePrices"" = '{}' WHERE ""ServicePrices"" IS NULL;",
        @"UPDATE ""StaffMembers"" SET ""Specialties"" = '[]' WHERE ""Specialties"" IS NULL;",
        @"UPDATE ""StaffMembers"" SET ""ServiceIds"" = '[]' WHERE ""ServiceIds"" IS NULL;",
        @"UPDATE ""StaffMembers"" SET ""ServiceCommissionRates"" = '{}' WHERE ""ServiceCommissionRates"" IS NULL;",
        @"ALTER TABLE IF EXISTS ""Appointments"" ADD COLUMN IF NOT EXISTS ""DelayMinutes"" integer DEFAULT 0 NOT NULL;",
        @"ALTER TABLE IF EXISTS ""Appointments"" ADD COLUMN IF NOT EXISTS ""CommissionRate"" numeric(5,2) DEFAULT 0 NOT NULL;",
        @"ALTER TABLE IF EXISTS ""Appointments"" ADD COLUMN IF NOT EXISTS ""CommissionEarned"" numeric(18,2) DEFAULT 0 NOT NULL;",
        @"ALTER TABLE IF EXISTS ""Appointments"" ADD COLUMN IF NOT EXISTS ""AdditionalServiceIds"" uuid[] DEFAULT '{}' NOT NULL;",
        @"CREATE TABLE IF NOT EXISTS ""StaffLeaveRequests"" (
                        ""Id"" uuid NOT NULL PRIMARY KEY,
                        ""StaffMemberId"" uuid NOT NULL,
                        ""LeaveType"" character varying(50) NOT NULL,
                        ""StartDate"" timestamp with time zone NOT NULL,
                        ""EndDate"" timestamp with time zone NOT NULL,
                        ""Reason"" character varying(1000),
                        ""Status"" character varying(50) NOT NULL,
                        ""AdminComment"" character varying(1000),
                        ""CreatedAt"" timestamp with time zone NOT NULL,
                        ""UpdatedAt"" timestamp with time zone NOT NULL
                    );",
        @"CREATE INDEX IF NOT EXISTS ""IX_StaffLeaveRequests_StaffMemberId_Status"" ON ""StaffLeaveRequests"" (""StaffMemberId"", ""Status"");",
        @"CREATE INDEX IF NOT EXISTS ""IX_StaffLeaveRequests_DateRange"" ON ""StaffLeaveRequests"" (""StartDate"", ""EndDate"");",
        @"CREATE TABLE IF NOT EXISTS ""Salons"" (
                        ""Id"" uuid NOT NULL PRIMARY KEY,
                        ""Name"" character varying(100) NOT NULL,
                        ""Slug"" character varying(100) NOT NULL,
                        ""PhoneNumber"" character varying(20) NOT NULL,
                        ""Address"" character varying(300) NOT NULL,
                        ""Description"" character varying(500),
                        ""IsActive"" boolean NOT NULL,
                        ""CreatedAt"" timestamp with time zone NOT NULL,
                        ""UpdatedAt"" timestamp with time zone NOT NULL
                    );",
        @"CREATE UNIQUE INDEX IF NOT EXISTS ""IX_Salons_Slug"" ON ""Salons"" (""Slug"");",
        @"ALTER TABLE IF EXISTS ""Salons"" ADD COLUMN IF NOT EXISTS ""OwnerUserId"" uuid;",
        @"ALTER TABLE IF EXISTS ""Salons"" ADD COLUMN IF NOT EXISTS ""LogoUrl"" character varying(500);",
        @"ALTER TABLE IF EXISTS ""Salons"" ADD COLUMN IF NOT EXISTS ""CoverImageUrl"" character varying(500);",
        @"ALTER TABLE IF EXISTS ""Salons"" ADD COLUMN IF NOT EXISTS ""ImageUrls"" text;",
        @"ALTER TABLE IF EXISTS ""Salons"" ADD COLUMN IF NOT EXISTS ""Latitude"" double precision;",
        @"ALTER TABLE IF EXISTS ""Salons"" ADD COLUMN IF NOT EXISTS ""Longitude"" double precision;",
        @"ALTER TABLE IF EXISTS ""Salons"" ALTER COLUMN ""Description"" TYPE character varying(2000);",
        @"ALTER TABLE IF EXISTS ""Salons"" ADD COLUMN IF NOT EXISTS ""Subtitle"" character varying(80);",
        @"ALTER TABLE IF EXISTS ""Salons"" ADD COLUMN IF NOT EXISTS ""District"" character varying(100);",
        @"ALTER TABLE IF EXISTS ""Salons"" ADD COLUMN IF NOT EXISTS ""City"" character varying(100) NOT NULL DEFAULT 'تهران';",
        @"ALTER TABLE IF EXISTS ""Salons"" ADD COLUMN IF NOT EXISTS ""MapUrl"" character varying(500);",
        @"ALTER TABLE IF EXISTS ""Salons"" ADD COLUMN IF NOT EXISTS ""Badge"" character varying(100);",
        @"ALTER TABLE IF EXISTS ""Salons"" ADD COLUMN IF NOT EXISTS ""Rating"" double precision NOT NULL DEFAULT 0;",
        @"ALTER TABLE IF EXISTS ""Salons"" ADD COLUMN IF NOT EXISTS ""ReviewCount"" integer NOT NULL DEFAULT 0;",
        @"CREATE TABLE IF NOT EXISTS ""SalonHours"" (
                        ""Id"" uuid NOT NULL PRIMARY KEY,
                        ""SalonId"" uuid NOT NULL,
                        ""DayOfWeek"" character varying(20) NOT NULL,
                        ""OpenTime"" time without time zone,
                        ""CloseTime"" time without time zone,
                        ""IsClosed"" boolean NOT NULL,
                        ""Note"" character varying(200),
                        ""CreatedAt"" timestamp with time zone NOT NULL,
                        ""UpdatedAt"" timestamp with time zone NOT NULL
                    );",
        @"CREATE UNIQUE INDEX IF NOT EXISTS ""IX_SalonHours_SalonId_DayOfWeek"" ON ""SalonHours"" (""SalonId"", ""DayOfWeek"");",
        @"ALTER TABLE IF EXISTS ""SalonServices"" ADD COLUMN IF NOT EXISTS ""SalonId"" uuid;",
        @"CREATE INDEX IF NOT EXISTS ""IX_SalonServices_SalonId"" ON ""SalonServices"" (""SalonId"");",
        @"ALTER TABLE IF EXISTS ""StaffMembers"" ADD COLUMN IF NOT EXISTS ""SalonId"" uuid;",
        @"CREATE INDEX IF NOT EXISTS ""IX_StaffMembers_SalonId"" ON ""StaffMembers"" (""SalonId"");",
        @"ALTER TABLE IF EXISTS ""PortfolioItems"" ADD COLUMN IF NOT EXISTS ""SalonId"" uuid;",
        @"CREATE INDEX IF NOT EXISTS ""IX_PortfolioItems_SalonId"" ON ""PortfolioItems"" (""SalonId"");",
        @"ALTER TABLE IF EXISTS ""StaffMembers"" ADD COLUMN IF NOT EXISTS ""SalonScore"" numeric(5,2);",
        @"ALTER TABLE IF EXISTS ""StaffLeaveRequests"" ADD COLUMN IF NOT EXISTS ""ReviewedAt"" timestamp with time zone;",
        @"ALTER TABLE IF EXISTS ""StaffLeaveRequests"" ADD COLUMN IF NOT EXISTS ""ReviewedBy"" uuid;"
    };

    public static async Task<List<string>> ExecuteEvolutionStatementsAsync(AppDbContext context,
        ILogger? logger = null, CancellationToken cancellationToken = default)
    {
        var logs = new List<string>();
        if (!context.Database.IsNpgsql()) return logs;

        // Serialize startup DDL across application instances while keeping statements independently committed.
        const string lockKey = "hashtextextended('BarberSalon schema evolution', 0)";
        await context.Database.OpenConnectionAsync(cancellationToken);
        try
        {
            await context.Database.ExecuteSqlRawAsync($"SELECT pg_advisory_lock({lockKey});", cancellationToken);
            foreach (var sql in EvolutionSqls)
            {
                try
                {
                    // EF Core treats braces as parameter placeholders, even inside SQL literals.
                    var escapedSql = sql.Replace("{", "{{").Replace("}", "}}");
                    await context.Database.ExecuteSqlRawAsync(escapedSql, cancellationToken);
                    logs.Add($"OK: {sql.Trim()}");
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    var msg = $"FAIL: {sql.Trim()} -> {ex.Message}";
                    logs.Add(msg);
                    logger?.LogWarning(ex, "Schema evolution warning: {Message}", msg);
                }
            }
        }
        finally
        {
            try
            {
                await context.Database.ExecuteSqlRawAsync($"SELECT pg_advisory_unlock({lockKey});", CancellationToken.None);
            }
            finally
            {
                await context.Database.CloseConnectionAsync();
            }
        }
        return logs;
    }


    /// <summary>
    /// Ensures the database schema is created and applies idempotent schema evolution statements without seeding any data.
    /// </summary>
    public static async Task InitializeSchemaAsync(IServiceProvider serviceProvider)
    {
        using var scope = serviceProvider.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        await context.Database.EnsureCreatedAsync();

        if (context.Database.IsRelational())
        {
            var logger = scope.ServiceProvider.GetService<ILogger<AppDbContext>>();
            await ExecuteEvolutionStatementsAsync(context, logger);
        }
    }

    public static async Task SeedAsync(IServiceProvider serviceProvider)
    {
        using var scope = serviceProvider.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        await context.Database.EnsureCreatedAsync();

        // Ensure schema evolution columns and tables exist if database was created prior to recent updates
        if (context.Database.IsRelational())
        {
            var logger = serviceProvider.GetService<Microsoft.Extensions.Logging.ILogger<AppDbContext>>();
            await ExecuteEvolutionStatementsAsync(context, logger);
        }

        var now = DateTime.UtcNow;

        // 1. Seed Test Users idempotently (Admin, Demo, VIP, Staff) for OTP authentication
        var adminUser = await context.Users.FirstOrDefaultAsync(u => u.PhoneNumber == "09120000000");
        if (adminUser == null)
        {
            adminUser = User.Create("09120000000", now, UserRole.Admin, "مدیر سیستم");
            context.Users.Add(adminUser);
        }

        var customerUser1 = await context.Users.FirstOrDefaultAsync(u => u.PhoneNumber == "09121234567");
        if (customerUser1 == null)
        {
            customerUser1 = User.Create("09121234567", now, UserRole.Customer, "علی احمدی");
            context.Users.Add(customerUser1);
        }

        var customerUser2 = await context.Users.FirstOrDefaultAsync(u => u.PhoneNumber == "09121112233");
        if (customerUser2 == null)
        {
            customerUser2 = User.Create("09121112233", now, UserRole.Customer, "سارا محمدی");
            context.Users.Add(customerUser2);
        }

        var staffUser1 = await context.Users.FirstOrDefaultAsync(u => u.PhoneNumber == "09121111111");
        if (staffUser1 == null)
        {
            staffUser1 = User.Create("09121111111", now, UserRole.Staff, "آقای کریمی");
            context.Users.Add(staffUser1);
        }

        await context.SaveChangesAsync();

        // 2. Seed Customer Entities for test accounts idempotently
        var customer1 = await context.Customers.FirstOrDefaultAsync(c => c.PhoneNumber == "09121234567");
        if (customer1 == null)
        {
            customer1 = Customer.Create("علی احمدی", "09121234567", "male", "مشتری تست دمو", customerUser1.Id);
            context.Customers.Add(customer1);
        }

        var customer2 = await context.Customers.FirstOrDefaultAsync(c => c.PhoneNumber == "09121112233");
        if (customer2 == null)
        {
            customer2 = Customer.Create("سارا محمدی", "09121112233", "female", "مشتری VIP", customerUser2.Id);
            context.Customers.Add(customer2);
        }

        await context.SaveChangesAsync();

        // 3. Seed Active Demo OTPs idempotently
        var testPhones = new[] { "09120000000", "09121234567", "09121112233", "09121111111" };
        foreach (var phone in testPhones)
        {
            var hasActiveOtp = await context.OtpCodes
                .AnyAsync(o => o.PhoneNumber == phone && !o.IsUsed && o.ExpiresAt > now);

            if (!hasActiveOtp)
            {
                var otp = OtpCode.Create(phone, "12345", now, TimeSpan.FromDays(365));
                context.OtpCodes.Add(otp);
            }
        }

        await context.SaveChangesAsync();

        // 4. Core salon seed data (services, staff, appointments, reviews, portfolio, etc.) is EMPTY by default.
        // This prevents dummy demo data from being populated for all users.
        // It is only populated if explicitly opted in via configuration (SeedDemoData: true).
        var configuration = scope.ServiceProvider.GetService<IConfiguration>();
        var seedDemoData = configuration?.GetValue<bool>("SeedDemoData") ?? false;
        if (seedDemoData)
        {
            await SeedDemoDataAsync(context, now, customer2, staffUser1);
        }
    }

    /// <summary>
    /// Seeds optional demo salon data (services, staff, sample appointments, reviews, portfolio).
    /// Only invoked when SeedDemoData is explicitly enabled in configuration.
    /// </summary>
    public static async Task SeedDemoDataAsync(AppDbContext context, DateTime now, Customer customer2, User staffUser1)
    {
        // Core Salon Data (Services, Staff, Appointments, Reviews, Portfolio, Reminders, Loyalty) if services do not exist
        if (!await context.SalonServices.AnyAsync())
        {
            // Services
            var s1 = SalonService.Create("کوتاهی مو", "کوتاهی و اصلاح حرفه‌ای موی سر با جدیدترین متدها", 45, 150_000, "haircut");
            var s2 = SalonService.Create("رنگ مو", "رنگ، مش، دکلره و بالیاژ با بهترین متریال", 90, 350_000, "color");
            var s3 = SalonService.Create("اصلاح صورت", "اصلاح صورت و خط‌کشی ریش و سبیل", 30, 80_000, "haircut");
            var s4 = SalonService.Create("شینیون", "استایل و شینیون مدرن مجلسی", 60, 250_000, "brushing");
            var s5 = SalonService.Create("کراتین مو", "احیا و صافی مو با کراتین برزیلی اصل", 120, 800_000, "keratin");
            var s6 = SalonService.Create("مش فویلی", "تکنیک مش فویلی و لایت حرفه‌ای", 150, 600_000, "color");
            var s7 = SalonService.Create("براشینگ", "فرم‌دهی و براشینگ ماندگار", 45, 120_000, "brushing");

            context.SalonServices.AddRange(s1, s2, s3, s4, s5, s6, s7);
            await context.SaveChangesAsync();

            // Staff Members
            var staff1 = StaffMember.Create(
                "آقای کریمی",
                "karimi",
                "09121111111",
                "آرایشگر با ۱۰ سال تجربه در زمینه کوتاهی و اصلاح مردانه. تخصص در fade، خط‌کشی و استایل‌های مدرن.",
                "آرایشگر ارشد",
                10,
                specialties: new List<string> { "fade", "اصلاح صورت", "خط‌کشی" },
                serviceIds: new List<Guid> { s1.Id, s3.Id, s7.Id },
                userId: staffUser1.Id,
                servicePrices: new Dictionary<Guid, decimal> { [s1.Id] = 180000m, [s3.Id] = 90000m, [s7.Id] = 130000m }
            );
            staff1.SetCommissionRates(40m, new Dictionary<Guid, decimal> { [s1.Id] = 50m });


            var staff2 = StaffMember.Create(
                "خانم احمدی",
                "ahmadi",
                "09129876543",
                "متخصص رنگ و هایلایت با تجربه کار در سالن‌های معتبر. تکنیک‌های balayage و ombré.",
                "متخصص رنگ",
                8,
                specialties: new List<string> { "balayage", "هایلایت", "رنگ دودی" },
                serviceIds: new List<Guid> { s2.Id, s4.Id, s5.Id, s6.Id },
                servicePrices: new Dictionary<Guid, decimal> { [s2.Id] = 400000m, [s4.Id] = 280000m, [s5.Id] = 850000m, [s6.Id] = 650000m }
            );

            var staff3 = StaffMember.Create(
                "آقای رضایی",
                "rezaei",
                "09123456789",
                "آرایشگر جوان و بااستعداد، متخصص fade مدرن، طراحی خط و استایلینگ ژورنالی.",
                "آرایشگر",
                5,
                specialties: new List<string> { "استایل", "فید مدرن" },
                serviceIds: new List<Guid> { s1.Id, s3.Id },
                servicePrices: new Dictionary<Guid, decimal> { [s1.Id] = 130000m, [s3.Id] = 75000m }
            );

            context.StaffMembers.AddRange(staff1, staff2, staff3);
            await context.SaveChangesAsync();

            // Additional sample customers
            var c2 = await context.Customers.FirstOrDefaultAsync(c => c.PhoneNumber == "09122223344");
            if (c2 == null)
            {
                c2 = Customer.Create("علی حسینی", "09122223344", "male", "ترجیح می‌دهد آخر هفته‌ها بیاید");
                context.Customers.Add(c2);
            }

            var c3 = await context.Customers.FirstOrDefaultAsync(c => c.PhoneNumber == "09123334455");
            if (c3 == null)
            {
                c3 = Customer.Create("مریم احمدی", "09123334455", "female", "");
                context.Customers.Add(c3);
            }

            await context.SaveChangesAsync();

            // Appointments
            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            var slot1 = TimeSlot.Create(today, new TimeOnly(10, 0), new TimeOnly(10, 45));
            var slot2 = TimeSlot.Create(today, new TimeOnly(11, 0), new TimeOnly(11, 30));
            var slot3 = TimeSlot.Create(today, new TimeOnly(14, 0), new TimeOnly(15, 30));

            var appt1 = Appointment.Create(customer2.Id, staff1.Id, s1.Id, slot1, s1.Price, "رزرو اول وقت");
            var appt2 = Appointment.Create(c2.Id, staff1.Id, s3.Id, slot2, s3.Price, "اصلاح صورت");
            var appt3 = Appointment.Create(c3.Id, staff2.Id, s2.Id, slot3, s2.Price, "رنگ مو");

            appt1.Confirm();
            appt2.Confirm();

            context.Appointments.AddRange(appt1, appt2, appt3);
            await context.SaveChangesAsync();

            // Reviews
            var r1 = Review.Create(customer2.Id, customer2.FullName, 5, "بسیار عالی و حرفه‌ای بود. ممنون از آقای کریمی.", staff1.Id, staff1.FullName, s1.Id, s1.Name, appt1.Id);
            var r2 = Review.Create(c3.Id, c3.FullName, 5, "رنگ مو دقیقا همونی شد که می‌خواستم.", staff2.Id, staff2.FullName, s2.Id, s2.Name, appt3.Id);
            context.Reviews.AddRange(r1, r2);

            // Portfolio
            var p1 = PortfolioItem.Create("فید کلاسیک و اصلاح ریش", "haircut", "/images/portfolio/p1-before.jpg", "/images/portfolio/p1-after.jpg", "اجرا توسط آقای کریمی", staff1.Id);
            var p2 = PortfolioItem.Create("بالیاژ کاراملی روی موی تیره", "color", "/images/portfolio/p2-before.jpg", "/images/portfolio/p2-after.jpg", "اجرا توسط خانم احمدی", staff2.Id);
            context.PortfolioItems.AddRange(p1, p2);

            // Reminders
            var rem1 = ReminderRule.Create("یادآوری ۲۴ ساعت قبل", "24h_before", "sms", "سلام {CustomerName} عزیز، نوبت شما فردا ساعت {Time} در سالن زیبایی رزرو است.");
            var rem2 = ReminderRule.Create("یادآوری ۲ ساعت قبل", "2h_before", "sms", "سلام {CustomerName}، نوبت شما تا ۲ ساعت دیگر ساعت {Time} آغاز می‌شود.");
            context.ReminderRules.AddRange(rem1, rem2);

            // Loyalty
            var loyalty1 = await context.LoyaltyAccounts.FirstOrDefaultAsync(l => l.CustomerId == customer2.Id);
            if (loyalty1 == null)
            {
                loyalty1 = LoyaltyAccount.Create(customer2.Id, "SARA100");
                loyalty1.AddPoints(450);
                context.LoyaltyAccounts.Add(loyalty1);
            }

            await context.SaveChangesAsync();
        }

        if (!await context.Salons.AnyAsync())
        {
            var demoSalons = new[]
            {
                Salon.Create(
                    "سالن زعفرانیه",
                    "zaferanieh",
                    "۰۲۱-۲۲۰۱۸۸۹۰",
                    "خیابان زعفرانیه، روبروی مرکز تجاری پالادیوم، عمارت لومینوس، طبقه ۳",
                    now,
                    description: "سالن زعفرانیه به عنوان پرچمدار کلوب لومینوس، تلفیقی استثنایی از هنر پیرایش کلاسیک اروپایی و مهمان‌نوازی اشرافی شرقی است.",
                    logoUrl: "https://images.unsplash.com/photo-1618005182384-a83a8bd57fbe?auto=format&fit=crop&w=200&q=80",
                    coverImageUrl: "https://images.unsplash.com/photo-1503951914875-452162b0f3f1?auto=format&fit=crop&w=1200&q=80",
                    imageUrls: new List<string>
                    {
                        "https://images.unsplash.com/photo-1503951914875-452162b0f3f1?auto=format&fit=crop&w=1200&q=80",
                        "https://images.unsplash.com/photo-1585747860715-2ba37e788b70?auto=format&fit=crop&w=800&q=80"
                    },
                    latitude: 35.807,
                    longitude: 51.417,
                    subtitle: "آتلیه سلطنتی",
                    district: "zaferanieh",
                    city: "تهران",
                    mapUrl: "https://maps.google.com/?q=35.807,51.417",
                    badge: "آتلیه پرچمدار (Flagship)",
                    rating: 4.9,
                    reviewCount: 184),
                Salon.Create(
                    "سالن نیاوران",
                    "niavaran",
                    "۰۲۱-۲۲۸۰۴۴۱۲",
                    "خیابان باهنر، نرسیده به چهارراه مژده، پلاک ۷۲",
                    now,
                    description: "سالن نیاوران با طراحی مینیمال و معاصر، ویژه آقایانی است که به دنبال استایل‌های مدرن و محیطی آرام هستند.",
                    logoUrl: "https://images.unsplash.com/photo-1507003211169-0a1dd7228f2d?auto=format&fit=crop&w=200&q=80",
                    coverImageUrl: "https://images.unsplash.com/photo-1585747860715-2ba37e788b70?auto=format&fit=crop&w=1200&q=80",
                    latitude: 35.812,
                    longitude: 51.455,
                    subtitle: "استودیو بلک لاین",
                    district: "niavaran",
                    city: "تهران",
                    mapUrl: "https://maps.google.com/?q=35.812,51.455",
                    rating: 4.8,
                    reviewCount: 142),
                Salon.Create(
                    "سالن شهرک غرب",
                    "shahrak",
                    "۰۲۱-۸۸۳۷۶۰۵۰",
                    "بلوار دادمان، روبروی مجتمع رویال، پلاک ۱۱۴",
                    now,
                    description: "سالن شهرک غرب با تأکید بر سلامت پوست، اسپا و مراقبت‌های دوره‌ای مو و ریش طراحی شده است.",
                    logoUrl: "https://images.unsplash.com/photo-1534528741775-53994a69daeb?auto=format&fit=crop&w=200&q=80",
                    coverImageUrl: "https://images.unsplash.com/photo-1599351431202-1e0f0137899a?auto=format&fit=crop&w=1200&q=80",
                    latitude: 35.772,
                    longitude: 51.354,
                    subtitle: "لانژ اختصاصی",
                    district: "shahrak",
                    city: "تهران",
                    mapUrl: "https://maps.google.com/?q=35.772,51.354",
                    rating: 4.9,
                    reviewCount: 210),
                Salon.Create(
                    "سالن فرشته",
                    "fereshteh",
                    "۰۲۱-۲۶۲۰۳۳۸۸",
                    "خیابان فرشته (شهید فیاضی)، بن‌بست پایتخت",
                    now,
                    description: "سالن فرشته محیطی کاملاً منحصر به اعضا با ورودی مجزا و محرمانه است.",
                    logoUrl: "https://images.unsplash.com/photo-1500648767791-00dcc994a43e?auto=format&fit=crop&w=200&q=80",
                    coverImageUrl: "https://images.unsplash.com/photo-1622286342621-4bd786c2447c?auto=format&fit=crop&w=1200&q=80",
                    latitude: 35.795,
                    longitude: 51.423,
                    subtitle: "کلوب پرایوت",
                    district: "fereshteh",
                    city: "تهران",
                    mapUrl: "https://maps.google.com/?q=35.795,51.423",
                    badge: "کلوب اختصاصی اعضا",
                    rating: 5.0,
                    reviewCount: 96)
            };

            context.Salons.AddRange(demoSalons);

            var weekdayDays = new[]
            {
                DayOfWeek.Saturday,
                DayOfWeek.Sunday,
                DayOfWeek.Monday,
                DayOfWeek.Tuesday,
                DayOfWeek.Wednesday
            };

            foreach (var salon in demoSalons)
            {
                foreach (var day in weekdayDays)
                {
                    context.SalonHours.Add(SalonHour.Create(salon.Id, day, new TimeOnly(10, 0), new TimeOnly(22, 30), false));
                }

                context.SalonHours.Add(SalonHour.Create(salon.Id, DayOfWeek.Thursday, new TimeOnly(9, 0), new TimeOnly(23, 0), false));
                context.SalonHours.Add(SalonHour.Create(salon.Id, DayOfWeek.Friday, null, null, true, "صرفاً نوبت‌های ویژه داماد و VIP"));
            }

            await context.SaveChangesAsync();
        }
    }
}
