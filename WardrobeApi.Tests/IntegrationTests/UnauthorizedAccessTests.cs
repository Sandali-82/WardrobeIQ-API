using FluentAssertions;
using System.Net;
using System.Net.Http.Json;
using WardrobeApi.Tests.TestHelpers;

namespace WardrobeApi.Tests.IntegrationTests;

// One place that proves every protected endpoint rejects a request with no
// token. Authorization runs before model binding, so an empty JSON body is
// enough for POST/PUT.
public class UnauthorizedAccessTests : IClassFixture<CustomWebApplicationFactory>
{
    private const string AnyId = "000000000000000000000000";
    private readonly HttpClient _client;

    public UnauthorizedAccessTests(CustomWebApplicationFactory factory)
    {
        _client = factory.CreateClient();
    }

    public static IEnumerable<object[]> ProtectedEndpoints() => new[]
    {
        // Clothing items
        new object[] { "GET", "/api/clothingitem" },
        new object[] { "GET", $"/api/clothingitem/{AnyId}" },
        new object[] { "PUT", $"/api/clothingitem/{AnyId}" },
        new object[] { "DELETE", $"/api/clothingitem/{AnyId}" },
        // Outfits
        new object[] { "GET", "/api/outfit" },
        new object[] { "GET", $"/api/outfit/{AnyId}" },
        new object[] { "POST", "/api/outfit" },
        new object[] { "PUT", $"/api/outfit/{AnyId}" },
        new object[] { "DELETE", $"/api/outfit/{AnyId}" },
        // Worn log
        new object[] { "GET", "/api/wornlog?from=2026-06-01&to=2026-06-30" },
        new object[] { "POST", "/api/wornlog" },
        new object[] { "DELETE", $"/api/wornlog/{AnyId}" },
        // Profile (including the Gemini-backed endpoints)
        new object[] { "GET", "/api/profile/face-shape" },
        new object[] { "GET", "/api/profile/body-shape" },
        new object[] { "GET", "/api/profile/undertone" },
        new object[] { "POST", "/api/profile/undertone" },
        new object[] { "GET", "/api/profile/styling-guide" },
        // Suggestions
        new object[] { "POST", "/api/suggestion/occasion" },
    };

    [Theory]
    [MemberData(nameof(ProtectedEndpoints))]
    public async Task ProtectedEndpoint_WithoutToken_ReturnsUnauthorized(string method, string url)
    {
        var request = new HttpRequestMessage(new HttpMethod(method), url);
        if (method is "POST" or "PUT")
            request.Content = JsonContent.Create(new { });

        var response = await _client.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
