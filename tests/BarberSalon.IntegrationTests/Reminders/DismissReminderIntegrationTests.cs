using System.Net;
using System.Net.Http.Headers;
using BarberSalon.IntegrationTests.Helpers;

namespace BarberSalon.IntegrationTests.Reminders;

public sealed class DismissReminderIntegrationTests(BarberSalonWebFactory factory) : IClassFixture<BarberSalonWebFactory>
{
    [Fact]
    public async Task DismissReminder_WithoutVerifiedLoginReturnsForbidden()
    {
        using var client = factory.GetClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/reminders/unknown/dismiss");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "mock_admin_token");
        var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }
}
