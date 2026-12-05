using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BarberSalon.Application.Reminders.Interfaces;
using Microsoft.Extensions.Configuration;

namespace BarberSalon.Infrastructure.ExternalServices;

/// <summary>Submits reminder messages through IPPanel Edge.</summary>
public sealed class IppanelReminderSender(HttpClient client, IConfiguration configuration) : IReminderSender
{
    /// <inheritdoc/>
    public async Task<bool> SendAsync(string phone, string message, CancellationToken cancellationToken = default)
    {
        var token = configuration["ReminderSms:ApiToken"];
        var sender = configuration["ReminderSms:SenderNumber"];
        if (string.IsNullOrWhiteSpace(token) || string.IsNullOrWhiteSpace(sender))
            return false;

        var recipient = phone.StartsWith("0", StringComparison.Ordinal) ? $"+98{phone[1..]}" : phone;
        using var request = new HttpRequestMessage(HttpMethod.Post, "https://edge.ippanel.com/v1/api/send");
        request.Headers.TryAddWithoutValidation("Authorization", token);
        request.Content = JsonContent.Create(new
        {
            sending_type = "webservice",
            from_number = sender,
            message,
            @params = new { recipients = new[] { recipient } }
        });

        using var response = await client.SendAsync(request, cancellationToken);
        if ((int)response.StatusCode is >= 400 and < 500 && response.StatusCode != HttpStatusCode.RequestTimeout)
            return false;

        response.EnsureSuccessStatusCode();
        using var payload = await response.Content.ReadFromJsonAsync<JsonDocument>(cancellationToken);
        return payload!.RootElement.GetProperty("meta").GetProperty("status").GetBoolean();
    }
}
