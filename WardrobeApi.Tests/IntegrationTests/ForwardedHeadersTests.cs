using FluentAssertions;
using System.Net.Http.Json;
using WardrobeApi.Tests.TestHelpers;

namespace WardrobeApi.Tests.IntegrationTests;

// The emailed links are built from the request, so they must use https when
// the hosting proxy says the original request was https.
public class ForwardedHeadersTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly HttpClient _client;
    private readonly CustomWebApplicationFactory _factory;

    public ForwardedHeadersTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    private async Task<string> RegisterAndGetConfirmLinkAsync(string? forwardedProto)
    {
        var email = $"test_{Guid.NewGuid():N}@example.com";
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/register")
        {
            Content = JsonContent.Create(new { name = "Test User", email, password = "password123" })
        };
        if (forwardedProto != null)
            request.Headers.Add("X-Forwarded-Proto", forwardedProto);

        await _client.SendAsync(request);

        return _factory.FakeEmailService.SentEmails.Last(e => e.ToEmail == email).ConfirmLink;
    }

    [Fact]
    public async Task ConfirmationLink_UsesHttps_WhenTheProxyForwardsHttps()
    {
        var link = await RegisterAndGetConfirmLinkAsync("https");

        link.Should().StartWith("https://");
    }

    [Fact]
    public async Task ConfirmationLink_UsesHttp_WhenNoForwardedHeaderIsSent()
    {
        var link = await RegisterAndGetConfirmLinkAsync(null);

        link.Should().StartWith("http://");
    }
}
