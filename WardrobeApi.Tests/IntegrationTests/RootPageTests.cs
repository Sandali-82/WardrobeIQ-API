using FluentAssertions;
using System.Net;
using WardrobeApi.Tests.TestHelpers;

namespace WardrobeApi.Tests.IntegrationTests;

public class RootPageTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly HttpClient _client;

    public RootPageTests(CustomWebApplicationFactory factory)
    {
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task Root_ReturnsALandingPageInsteadOfNotFound()
    {
        var response = await _client.GetAsync("/");
        var body = await response.Content.ReadAsStringAsync();

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.Should().Be("text/html");
        body.Should().Contain("WardrobeIQ API");
    }

    [Fact]
    public async Task Root_DoesNotContainAnyFormOrPasswordField()
    {
        var body = await (await _client.GetAsync("/")).Content.ReadAsStringAsync();

        body.Should().NotContain("<form");
        body.Should().NotContain("password");
    }
}
