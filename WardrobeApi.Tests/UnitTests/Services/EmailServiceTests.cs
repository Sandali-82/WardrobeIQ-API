using FluentAssertions;
using Microsoft.Extensions.Configuration;
using System.Net;
using WardrobeApi.Services;
using WardrobeApi.Tests.TestHelpers;

namespace WardrobeApi.Tests.UnitTests.Services;

public class EmailServiceTests
{
    private const string ApiKey = "test-brevo-api-key-secret";

    private static EmailService CreateService(
        FakeHttpMessageHandler handler)
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["EmailSettings:SenderName"] = "WardrobeIQ Test",
                ["EmailSettings:SenderEmail"] = "test@example.com",
                ["EmailSettings:BrevoApiKey"] = ApiKey
            })
            .Build();

        return new EmailService(config, new HttpClient(handler));
    }

    [Fact]
    public async Task SendConfirmationEmail_WhenBrevoFails_ThrowsSafeException()
    {
        var handler = new FakeHttpMessageHandler()
            .Respond(
                HttpStatusCode.BadGateway,
                $"provider-internal-detail {ApiKey}");

        var service = CreateService(handler);

        Func<Task> act = () =>
            service.SendConfirmationEmailAsync(
                "user@example.com",
                "https://example.com/confirm");

        var exception = await act.Should()
            .ThrowAsync<HttpRequestException>();

        exception.Which.StatusCode.Should()
            .Be(HttpStatusCode.BadGateway);

        exception.Which.Message.Should()
            .NotContain("provider-internal-detail");

        exception.Which.Message.Should()
            .NotContain(ApiKey);
    }

    [Fact]
    public async Task SendConfirmationEmail_WhenBrevoSucceeds_CompletesSuccessfully()
    {
        var handler = new FakeHttpMessageHandler()
            .Respond(HttpStatusCode.OK, "{}");

        var service = CreateService(handler);

        var act = () => service.SendConfirmationEmailAsync(
            "user@example.com",
            "https://example.com/confirm");

        await act.Should().NotThrowAsync();

        handler.RequestUrls.Should().ContainSingle()
            .Which.Should()
            .Be("https://api.brevo.com/v3/smtp/email");
    }
}
