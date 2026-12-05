using System.Net;
using System.Text;
using System.Text.Json;
using BarberSalon.Infrastructure.ExternalServices;
using Microsoft.Extensions.Configuration;

namespace BarberSalon.IntegrationTests.Reminders;

public sealed class IppanelReminderSenderTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task GatewayRequestSendsNormalizedRecipientAndReportsAcceptance(bool accepted)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ReminderSms:ApiToken"] = "test-token",
            ["ReminderSms:SenderNumber"] = "+983000505"
        }).Build();
        using var client = new HttpClient(new GatewayHandler(accepted));
        var sender = new IppanelReminderSender(client, config);

        Assert.Equal(accepted, await sender.SendAsync("09127654401", "Service reminder"));
    }

    private sealed class GatewayHandler(bool accepted) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal("https://edge.ippanel.com/v1/api/send", request.RequestUri!.AbsoluteUri);
            Assert.Equal("test-token", Assert.Single(request.Headers.GetValues("Authorization")));
            using var document = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken));
            var body = document.RootElement;
            Assert.Equal("webservice", body.GetProperty("sending_type").GetString());
            Assert.Equal("+983000505", body.GetProperty("from_number").GetString());
            Assert.Equal("Service reminder", body.GetProperty("message").GetString());
            Assert.Equal("+989127654401", body.GetProperty("params").GetProperty("recipients")[0].GetString());

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(accepted ? """{"meta":{"status":true}}""" : """{"meta":{"status":false}}""",
                    Encoding.UTF8, "application/json")
            };
        }
    }
}
