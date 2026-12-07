using System.Net;
using System.Net.Http.Json;
using BarberSalon.API.Common;
using BarberSalon.Application.SalonServices.DTOs;
using BarberSalon.Domain.SalonServices.Entities;
using BarberSalon.Infrastructure.Persistence;
using BarberSalon.IntegrationTests.Helpers;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BarberSalon.IntegrationTests.SalonServices;

public sealed class ServiceToggleActiveIntegrationTests : IClassFixture<BarberSalonWebFactory>
{
    private readonly HttpClient _client;
    private readonly BarberSalonWebFactory _factory;

    public ServiceToggleActiveIntegrationTests(BarberSalonWebFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task PutService_WithIsActiveFalse_TogglesOffAndPersists()
    {
        // Arrange
        Guid serviceId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var s = SalonService.Create("کوتاهی تست ضامن", 30, 200000, "Hair");
            db.SalonServices.Add(s);
            await db.SaveChangesAsync();
            serviceId = s.Id;
        }

        var updatePayload = new
        {
            name = "کوتاهی تست ضامن",
            description = "توضیح",
            durationMinutes = 30,
            price = 200000,
            category = "Hair",
            isActive = false
        };

        // Act
        var response = await _client.PutAsJsonAsync($"/api/v1/salon-services/{serviceId}", updatePayload);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var envelope = await response.Content.ReadFromJsonAsync<ApiResponse<SalonServiceDto>>();
        envelope.Should().NotBeNull();
        envelope!.Data.IsActive.Should().BeFalse();

        // Verify in DB
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var dbService = await db.SalonServices.FirstOrDefaultAsync(x => x.Id == serviceId);
            dbService.Should().NotBeNull();
            dbService!.IsActive.Should().BeFalse();
        }
    }

    [Fact]
    public async Task PutService_WithIsActiveTrue_ReactivatesServiceAndPersists()
    {
        // Arrange
        Guid serviceId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var s = SalonService.Create("کوتاهی غیرفعال", 45, 250000, "Hair");
            s.Archive();
            db.SalonServices.Add(s);
            await db.SaveChangesAsync();
            serviceId = s.Id;
        }

        var updatePayload = new
        {
            name = "کوتاهی غیرفعال",
            description = "توضیح مجدد",
            durationMinutes = 45,
            price = 250000,
            category = "Hair",
            isActive = true
        };

        // Act
        var response = await _client.PutAsJsonAsync($"/api/v1/salon-services/{serviceId}", updatePayload);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var envelope = await response.Content.ReadFromJsonAsync<ApiResponse<SalonServiceDto>>();
        envelope.Should().NotBeNull();
        envelope!.Data.IsActive.Should().BeTrue();

        // Verify in DB
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var dbService = await db.SalonServices.FirstOrDefaultAsync(x => x.Id == serviceId);
            dbService.Should().NotBeNull();
            dbService!.IsActive.Should().BeTrue();
        }
    }

    [Fact]
    public async Task GetServices_WithStatusAllOrAdminToken_RetainsInactiveServices_AndEditPreservesInactiveStatus()
    {
        Guid serviceId;
        var uniqueName = $"سرویس غیرفعال {Guid.NewGuid():N}";
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var s = SalonService.Create(uniqueName, 30, 150000, "Hair");
            db.SalonServices.Add(s);
            await db.SaveChangesAsync();
            serviceId = s.Id;
        }

        // Turn off via PUT (isActive: false)
        var disableResponse = await _client.PutAsJsonAsync($"/api/v1/salon-services/{serviceId}", new
        {
            name = uniqueName,
            description = "توضیح",
            durationMinutes = 30,
            price = 150000,
            category = "Hair",
            isActive = false
        });
        disableResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        // 1. Public default GET still hides inactive service
        var publicList = await _client.GetFromJsonAsync<ApiResponse<List<SalonServiceDto>>>("/api/v1/salon-services");
        publicList!.Data.Should().NotContain(s => s.Id == serviceId);

        // 2. GET with ?status=all returns inactive service
        var allList = await _client.GetFromJsonAsync<ApiResponse<List<SalonServiceDto>>>("/api/v1/salon-services?status=all");
        allList!.Data.Should().Contain(s => s.Id == serviceId && !s.IsActive);

        // 3. GET with ?status=inactive returns inactive service
        var inactiveList = await _client.GetFromJsonAsync<ApiResponse<List<SalonServiceDto>>>("/api/v1/salon-services?status=inactive");
        inactiveList!.Data.Should().Contain(s => s.Id == serviceId && !s.IsActive);

        // 4. GET as Admin without status query retains inactive service
        using var adminReq = new HttpRequestMessage(HttpMethod.Get, "/api/v1/salon-services");
        adminReq.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", "mock_admin_token");
        var adminRes = await _client.SendAsync(adminReq);
        adminRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var adminList = await adminRes.Content.ReadFromJsonAsync<ApiResponse<List<SalonServiceDto>>>();
        adminList!.Data.Should().Contain(s => s.Id == serviceId && !s.IsActive);

        // 5. Editing inactive service without isActive field preserves IsActive == false
        var editResponse = await _client.PutAsJsonAsync($"/api/v1/salon-services/{serviceId}", new
        {
            name = $"{uniqueName} ویرایش",
            description = "توضیح جدید",
            durationMinutes = 45,
            price = 180000,
            category = "Hair"
        });
        editResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var edited = await editResponse.Content.ReadFromJsonAsync<ApiResponse<SalonServiceDto>>();
        edited!.Data.IsActive.Should().BeFalse();

        // 6. PATCH toggle-active re-enables service
        var toggleResponse = await _client.PatchAsync($"/api/v1/salon-services/{serviceId}/toggle-active", null);
        toggleResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var toggled = await toggleResponse.Content.ReadFromJsonAsync<ApiResponse<SalonServiceDto>>();
        toggled!.Data.IsActive.Should().BeTrue();
    }
}
