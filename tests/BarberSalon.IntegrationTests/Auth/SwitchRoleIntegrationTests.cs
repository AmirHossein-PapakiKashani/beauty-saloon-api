using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using BarberSalon.Domain.Auth.Entities;
using BarberSalon.Domain.Auth.Enums;
using BarberSalon.Infrastructure.Persistence;
using BarberSalon.IntegrationTests.Helpers;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BarberSalon.IntegrationTests.Auth;

public sealed class SwitchRoleIntegrationTests : IClassFixture<BarberSalonWebFactory>
{
    private readonly BarberSalonWebFactory _factory;
    private readonly HttpClient _client;
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    public SwitchRoleIntegrationTests(BarberSalonWebFactory factory)
    {
        _factory = factory;
        _client = factory.GetClient();
    }

    private async Task<(Guid UserId, string Token)> SeedAndLoginAsync(string phone, UserRole role)
    {
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var user = User.Create(phone, DateTime.UtcNow.AddDays(-1), role, $"{role} User");
            var otp = OtpCode.Create(phone, "54321", DateTime.UtcNow);
            db.Users.Add(user);
            db.OtpCodes.Add(otp);
            await db.SaveChangesAsync();
        }

        var verifyRes = await _client.PostAsJsonAsync("/api/v1/auth/verify-otp", new { phoneNumber = phone, code = "54321" });
        verifyRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var json = await verifyRes.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        var data = json.GetProperty("data");
        return (data.GetProperty("user").GetProperty("id").GetGuid(), data.GetProperty("token").GetString()!);
    }

    [Fact]
    public async Task Staff_CanSwitchToCustomer_AndSwitchBackToStaff()
    {
        var (_, staffToken) = await SeedAndLoginAsync("09127001122", UserRole.Staff);

        using var toCustomerReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/switch-role")
        {
            Content = JsonContent.Create(new { targetRole = "customer" })
        };
        toCustomerReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", staffToken);
        var toCustomerRes = await _client.SendAsync(toCustomerReq);
        toCustomerRes.StatusCode.Should().Be(HttpStatusCode.OK);

        var customerPayload = (await toCustomerRes.Content.ReadFromJsonAsync<JsonElement>(JsonOptions)).GetProperty("data");
        customerPayload.GetProperty("activeRole").GetString().Should().Be("Customer");
        customerPayload.GetProperty("baseRole").GetString().Should().Be("Staff");
        var customerToken = customerPayload.GetProperty("token").GetString()!;

        // While in Customer mode, staff endpoint returns 403 Forbidden
        using var staffOnlyReq = new HttpRequestMessage(HttpMethod.Get, "/api/v1/staff/me");
        staffOnlyReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", customerToken);
        var staffOnlyRes = await _client.SendAsync(staffOnlyReq);
        staffOnlyRes.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // Switch back from Customer mode to Staff mode using the Customer-mode token
        using var backToStaffReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/switch-role")
        {
            Content = JsonContent.Create(new { targetRole = "staff" })
        };
        backToStaffReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", customerToken);
        var backToStaffRes = await _client.SendAsync(backToStaffReq);
        backToStaffRes.StatusCode.Should().Be(HttpStatusCode.OK);

        var restored = (await backToStaffRes.Content.ReadFromJsonAsync<JsonElement>(JsonOptions)).GetProperty("data");
        restored.GetProperty("activeRole").GetString().Should().Be("Staff");
    }

    [Fact]
    public async Task Admin_CanSwitchToCustomer_AndSwitchBackWithReminderAdminClaim()
    {
        var (_, adminToken) = await SeedAndLoginAsync("09127003344", UserRole.Admin);

        using var toCustomerReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/switch-role")
        {
            Content = JsonContent.Create(new { targetRole = "customer" })
        };
        toCustomerReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var toCustomerRes = await _client.SendAsync(toCustomerReq);
        toCustomerRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var customerToken = (await toCustomerRes.Content.ReadFromJsonAsync<JsonElement>(JsonOptions))
            .GetProperty("data").GetProperty("token").GetString()!;

        // Admin-protected reminder action blocked while in Customer mode
        using var adminBlockedReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/reminders/test-reminder/dismiss");
        adminBlockedReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", customerToken);
        var adminBlockedRes = await _client.SendAsync(adminBlockedReq);
        adminBlockedRes.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // /auth/me reflects baseRole=Admin and activeRole=Customer
        using var meReq = new HttpRequestMessage(HttpMethod.Get, "/api/v1/auth/me");
        meReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", customerToken);
        var meRes = await _client.SendAsync(meReq);
        meRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var meData = (await meRes.Content.ReadFromJsonAsync<JsonElement>(JsonOptions)).GetProperty("data");
        meData.GetProperty("baseRole").GetString().Should().Be("Admin");
        meData.GetProperty("activeRole").GetString().Should().Be("Customer");
        meData.GetProperty("canSwitchToCustomer").GetBoolean().Should().BeTrue();

        // Switch back to Admin
        using var backToAdminReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/switch-role")
        {
            Content = JsonContent.Create(new { targetRole = "admin" })
        };
        backToAdminReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", customerToken);
        var backToAdminRes = await _client.SendAsync(backToAdminReq);
        backToAdminRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var restoredToken = (await backToAdminRes.Content.ReadFromJsonAsync<JsonElement>(JsonOptions))
            .GetProperty("data").GetProperty("token").GetString()!;

        // Restored token passes ReminderAdminSession authorization policy again (reaches controller, returns Conflict for missing ID rather than 401/403)
        using var adminOkReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/reminders/test-reminder/dismiss");
        adminOkReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", restoredToken);
        var adminOkRes = await _client.SendAsync(adminOkReq);
        adminOkRes.StatusCode.Should().NotBe(HttpStatusCode.Unauthorized);
        adminOkRes.StatusCode.Should().NotBe(HttpStatusCode.Forbidden);
        adminOkRes.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Customer_CannotEscalateToStaffOrAdmin_Returns403Forbidden()
    {
        var (_, customerToken) = await SeedAndLoginAsync("09127005566", UserRole.Customer);

        using var escalateReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/switch-role")
        {
            Content = JsonContent.Create(new { targetRole = "admin" })
        };
        escalateReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", customerToken);
        var res = await _client.SendAsync(escalateReq);
        res.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task SwitchRole_WithoutAuth_Returns401Unauthorized()
    {
        var res = await _client.PostAsJsonAsync("/api/v1/auth/switch-role", new { targetRole = "customer" });
        res.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
