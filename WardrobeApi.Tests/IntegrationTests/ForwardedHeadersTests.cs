using FluentAssertions;
using System.Net.Http.Json;
using WardrobeApi.Tests.TestHelpers;

namespace WardrobeApi.Tests.IntegrationTests;

public class ForwardedHeadersTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly HttpClient _client;
    private readonly CustomWebApplicationFactory _factory;

    public ForwardedHeadersTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    private async Task<string> RegisterAndGetConfirmLinkAsync(
        string? forwardedProto,
        string? host)
    {
        var email = $"test_{Guid.NewGuid():N}@example.com";

        var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/register")
        {
            Content = JsonContent.Create(new
            {
                name = "Test User",
                email,
                password = "password123"
            })
        };

        if (forwardedProto != null)
        {
            request.Headers.Add("X-Forwarded-Proto", forwardedProto);
        }

        if (host != null)
        {
            request.Headers.Host = host;
        }

        using var response = await _client.SendAsync(request);

        response.IsSuccessStatusCode.Should().BeTrue();

        return _factory.FakeEmailService.SentEmails
            .Last(e => e.ToEmail == email)
            .ConfirmLink;
    }

    [Fact]
    public async Task ConfirmationLink_UsesConfiguredBaseUrl_WhenNoForwardedHeadersAreSent()
    {
        var link = await RegisterAndGetConfirmLinkAsync(null, null);

        link.Should().StartWith(
            "https://api.example.test/api/auth/confirm-email?");
    }

    [Theory]
    [InlineData("http", "attacker.example")]
    [InlineData("https", "attacker.example")]
    [InlineData("http", "malicious.example")]
    public async Task ConfirmationLink_IgnoresSpoofedHostAndForwardedProto(
        string forwardedProto,
        string host)
    {
        var link = await RegisterAndGetConfirmLinkAsync(forwardedProto, host);

        link.Should().StartWith(
            "https://api.example.test/api/auth/confirm-email?");

        link.Should().NotContain(host);
    }
}