using System.Net;
using System.Net.Http.Json;
using WardrobeApi.Tests.TestHelpers;

namespace WardrobeApi.Tests.IntegrationTests;

public class AuthRateLimitingTests
{
    [Theory]
    [InlineData("/api/auth/login", 10)]
    [InlineData("/api/auth/register", 5)]
    [InlineData("/api/auth/forgot-password", 3)]
    [InlineData("/api/auth/resend-confirmation", 3)]
    [InlineData("/api/auth/request-email-change", 3)]
    public async Task AuthEndpoint_WhenRequestLimitExceeded_Returns429(
        string endpoint,
        int allowedRequests)
    {
        // Create a fresh factory for each test case so that
        // rate-limit counters from other tests cannot interfere.
        using var factory = new RateLimitedWebApplicationFactory();
        using var client = factory.CreateClient();

        // Send requests up to the configured limit.
        for (var i = 0; i < allowedRequests; i++)
        {
            var response = await client.PostAsJsonAsync(
                endpoint,
                new { });

            Assert.NotEqual(
                HttpStatusCode.TooManyRequests,
                response.StatusCode);
        }

        // The next request should be rejected.
        var rejectedResponse = await client.PostAsJsonAsync(
            endpoint,
            new { });

        Assert.Equal(
            HttpStatusCode.TooManyRequests,
            rejectedResponse.StatusCode);
    }
}
