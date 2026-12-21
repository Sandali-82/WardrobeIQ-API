using System.Net;
using System.Net.Http.Json;
using WardrobeApi.Tests.TestHelpers;

namespace WardrobeApi.Tests.IntegrationTests;

public class GeminiRateLimitingTests
{
    [Fact]
    public async Task GeminiEndpoints_WhenSharedLimitExceeded_Returns429()
    {
        using var factory = new RateLimitedWebApplicationFactory();
        using var client = factory.CreateClient();

        var (token, _) =
            await AuthTestHelper.RegisterAndLoginAsync(client, factory);

        AuthTestHelper.UseToken(client, token);

        var endpoints = new[]
        {
            new HttpRequestMessage(
                HttpMethod.Post,
                "/api/profile/undertone")
            {
                Content = JsonContent.Create(new { })
            },
            new HttpRequestMessage(
                HttpMethod.Get,
                "/api/profile/styling-guide"),
            new HttpRequestMessage(
                HttpMethod.Post,
                "/api/suggestion/occasion")
            {
                Content = JsonContent.Create(new { })
            }
        };

        try
        {
            // All three endpoints share the same user quota.
            for (var i = 0; i < 10; i++)
            {
                var endpoint = endpoints[i % endpoints.Length];

                using var request = new HttpRequestMessage(
                    endpoint.Method,
                    endpoint.RequestUri);

                if (endpoint.Content is not null)
                {
                    request.Content = JsonContent.Create(new { });
                }

                using var response = await client.SendAsync(request);

                Assert.NotEqual(
                    HttpStatusCode.TooManyRequests,
                    response.StatusCode);
            }

            // The eleventh request must be rejected.
            using var rejectedResponse =
                await client.GetAsync("/api/profile/styling-guide");

            Assert.Equal(
                HttpStatusCode.TooManyRequests,
                rejectedResponse.StatusCode);

            Assert.True(
                rejectedResponse.Headers.RetryAfter is not null,
                "429 response should include a Retry-After header.");
        }
        finally
        {
            foreach (var endpoint in endpoints)
            {
                endpoint.Dispose();
            }
        }
    }

    [Fact]
    public async Task GeminiRateLimit_WhenDifferentUserMakesRequest_DoesNotShareQuota()
    {
        using var factory = new RateLimitedWebApplicationFactory();
        using var client = factory.CreateClient();

        var (firstToken, _) =
            await AuthTestHelper.RegisterAndLoginAsync(client, factory);

        AuthTestHelper.UseToken(client, firstToken);

        // Exhaust the first user's Gemini quota.
        for (var i = 0; i < 10; i++)
        {
            using var response = await client.GetAsync(
                "/api/profile/styling-guide");

            Assert.NotEqual(
                HttpStatusCode.TooManyRequests,
                response.StatusCode);
        }

        // Register and authenticate a different user.
        var (secondToken, _) =
            await AuthTestHelper.RegisterAndLoginAsync(client, factory);

        AuthTestHelper.UseToken(client, secondToken);

        // The second user should have an independent quota.
        using var secondUserResponse = await client.GetAsync(
            "/api/profile/styling-guide");

        Assert.NotEqual(
            HttpStatusCode.TooManyRequests,
            secondUserResponse.StatusCode);
    }
}

