using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BarberSalon.Application.Auth.DTOs;
using BarberSalon.Domain.Auth.Entities;
using BarberSalon.Infrastructure.Persistence;
using BarberSalon.IntegrationTests.Helpers;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BarberSalon.IntegrationTests.Auth;

public class SendOtpIntegrationTests : IClassFixture<BarberSalonWebFactory>
{
    private const string Endpoint = "/api/v1/auth/send-otp";
    private readonly HttpClient _client;
    private readonly BarberSalonWebFactory _factory;

    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    public SendOtpIntegrationTests(BarberSalonWebFactory factory)
    {
        _factory = factory;
        _client = factory.GetClient();
    }

    [Fact]
    public async Task SendOtp_WithValidPhoneNumber_Returns200AndSavesOtpToDatabase()
    {
        // Arrange
        var request = new SendOtpRequest("09123456789");

        // Act
        var response = await _client.PostAsJsonAsync(Endpoint, request);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var envelope = await response.Content.ReadFromJsonAsync<ApiResponseEnvelope<SendOtpResponse>>(JsonOptions);
        envelope.Should().NotBeNull();
        envelope!.Success.Should().BeTrue();
        envelope.Data.Should().NotBeNull();
        envelope.Data!.Sent.Should().BeTrue();
        envelope.Data.ExpiresInSeconds.Should().Be(300);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var savedOtp = await db.OtpCodes
            .OrderByDescending(o => o.CreatedAt)
            .FirstOrDefaultAsync(o => o.PhoneNumber == "09123456789");

        savedOtp.Should().NotBeNull();
        savedOtp!.Code.Should().HaveLength(5);
        savedOtp.IsUsed.Should().BeFalse();
    }

    [Fact]
    public async Task SendOtp_WithEmptyPhoneNumber_Returns400BadRequest()
    {
        // Arrange
        var request = new SendOtpRequest("");

        // Act
        var response = await _client.PostAsJsonAsync(Endpoint, request);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var envelope = await response.Content.ReadFromJsonAsync<ApiResponseEnvelope<object?>>(JsonOptions);
        envelope.Should().NotBeNull();
        envelope!.Success.Should().BeFalse();
    }

    [Fact]
    public async Task SendOtp_WithInvalidPhoneNumberFormat_Returns400BadRequest()
    {
        // Arrange
        var request = new SendOtpRequest("1234");

        // Act
        var response = await _client.PostAsJsonAsync(Endpoint, request);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var envelope = await response.Content.ReadFromJsonAsync<ApiResponseEnvelope<object?>>(JsonOptions);
        envelope.Should().NotBeNull();
        envelope!.Success.Should().BeFalse();
    }

    [Fact]
    public async Task SendOtp_AfterCooldownExpires_InvalidatesPreviousCodesInDatabase()
    {
        // Arrange
        var phone = "09129998877";
        using (var seedScope = _factory.Services.CreateScope())
        {
            var seedDb = seedScope.ServiceProvider.GetRequiredService<AppDbContext>();
            seedDb.OtpCodes.Add(OtpCode.Create(phone, "11111", DateTime.UtcNow.AddMinutes(-2)));
            await seedDb.SaveChangesAsync();
        }

        // Act
        var response2 = await _client.PostAsJsonAsync(Endpoint, new SendOtpRequest(phone));
        response2.StatusCode.Should().Be(HttpStatusCode.OK);

        // Assert
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var otps = await db.OtpCodes
            .Where(o => o.PhoneNumber == phone)
            .OrderBy(o => o.CreatedAt)
            .ToListAsync();

        otps.Should().HaveCount(2);
        otps[0].IsUsed.Should().BeTrue();
        otps[1].IsUsed.Should().BeFalse();
    }

    [Fact]
    public async Task SendOtp_StoresRandomCodesAndVerifyOtpConsumesTheLatestCode()
    {
        const string phone = "09121234567";
        var codes = new List<string>();
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        db.OtpCodes.Add(OtpCode.Create(phone, "99887", DateTime.UtcNow.AddMinutes(-2)));
        await db.SaveChangesAsync();

        var testPhones = new[] { "09121234501", "09121234502", "09121234503", "09121234504", phone };
        foreach (var targetPhone in testPhones)
        {
            using var sent = await _client.PostAsJsonAsync(Endpoint, new SendOtpRequest(targetPhone));
            sent.StatusCode.Should().Be(HttpStatusCode.OK);
            var code = await db.OtpCodes
                .Where(otp => otp.PhoneNumber == targetPhone && !otp.IsUsed)
                .Select(otp => otp.Code)
                .SingleAsync();
            code.Should().MatchRegex("^[0-9]{5}$").And.NotBe("12345");
            codes.Add(code);
        }

        codes.Distinct().Should().HaveCountGreaterThan(1);

        const string verifyEndpoint = "/api/v1/auth/verify-otp";
        var request = new VerifyOtpRequest(phone, codes[^1]);
        using var verified = await _client.PostAsJsonAsync(verifyEndpoint, request);
        verified.StatusCode.Should().Be(HttpStatusCode.OK);
        using var replayed = await _client.PostAsJsonAsync(verifyEndpoint, request);
        replayed.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task SendOtp_WithinCooldownWindow_Returns429TooManyRequests_AndKeepsExistingOtpActive()
    {
        const string phone = "09126665544";

        var firstResponse = await _client.PostAsJsonAsync(Endpoint, new SendOtpRequest(phone));
        firstResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        var secondResponse = await _client.PostAsJsonAsync(Endpoint, new SendOtpRequest(phone));
        secondResponse.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        secondResponse.Headers.RetryAfter.Should().NotBeNull();

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var activeOtps = await db.OtpCodes.Where(o => o.PhoneNumber == phone && !o.IsUsed).ToListAsync();
        activeOtps.Should().HaveCount(1);
    }

    [Fact]
    public async Task SendOtp_WhenFixedTestCodeConfigured_IssuesConfiguredCodeAndAllowsVerify()
    {
        using var customFactory = _factory.WithWebHostBuilder(builder =>
            builder.UseSetting("Otp:FixedTestCode", "11111"));
        var client = customFactory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });
        const string phone = "09127778899";

        var sendRes = await client.PostAsJsonAsync(Endpoint, new SendOtpRequest(phone));
        sendRes.StatusCode.Should().Be(HttpStatusCode.OK);

        var verifyRes = await client.PostAsJsonAsync("/api/v1/auth/verify-otp", new VerifyOtpRequest(phone, "11111"));
        verifyRes.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    private sealed record ApiResponseEnvelope<T>(T? Data, bool Success, string Message);
}
