using System.Net;
using System.Net.Http.Json;
using WardrobeApi.Tests.TestHelpers;

namespace WardrobeApi.Tests.IntegrationTests;

public class ForwardedHeadersSecurityTests
{
    [Fact]
    public async Task LoginRateLimit_ChangingXForwardedFor_DoesNotResetLimit()
    {
        using var factory = new RateLimitedWebApplicationFactory();
        using var client = factory.CreateClient();

        const string clientIp = "203.0.113.10";

        // Keep CF-Connecting-IP unchanged while changing
        // the client-supplied X-Forwarded-For value.
        for (var i = 1; i <= 10; i++)
        {
            using var response = await SendLoginAsync(
                client,
                clientIp,
                $"198.51.100.{i}");

            Assert.NotEqual(
                HttpStatusCode.TooManyRequests,
                response.StatusCode);
        }

        // Changing X-Forwarded-For must not create a new quota.
        using var rejectedResponse = await SendLoginAsync(
            client,
            clientIp,
            "198.51.100.99");

        Assert.Equal(
            HttpStatusCode.TooManyRequests,
            rejectedResponse.StatusCode);
    }

    [Fact]
    public async Task LoginRateLimit_DifferentCfConnectingIp_UsesSeparateQuota()
    {
        using var factory = new RateLimitedWebApplicationFactory();
        using var client = factory.CreateClient();

        const string firstIp = "203.0.113.10";
        const string secondIp = "203.0.113.11";

        // Exhaust the first IP's quota.
        for (var i = 0; i < 10; i++)
        {
            using var response = await SendLoginAsync(
                client,
                firstIp);

            Assert.NotEqual(
                HttpStatusCode.TooManyRequests,
                response.StatusCode);
        }

        using var rejectedResponse = await SendLoginAsync(
            client,
            firstIp);

        Assert.Equal(
            HttpStatusCode.TooManyRequests,
            rejectedResponse.StatusCode);

        // A different client IP should have an independent quota.
        using var secondIpResponse = await SendLoginAsync(
            client,
            secondIp);

        Assert.NotEqual(
            HttpStatusCode.TooManyRequests,
            secondIpResponse.StatusCode);
    }

    [Fact]
    public async Task LoginRateLimit_MissingOrInvalidCfConnectingIp_UsesSharedUnknownPartition()
    {
        using var factory = new RateLimitedWebApplicationFactory();
        using var client = factory.CreateClient();

        // Missing and invalid IP values must not create
        // separate rate-limit partitions.
        for (var i = 0; i < 10; i++)
        {
            var cfIp = i % 2 == 0
                ? null
                : "not-a-valid-ip";

            using var response = await SendLoginAsync(
                client,
                cfIp,
                $"198.51.100.{i}");

            Assert.NotEqual(
                HttpStatusCode.TooManyRequests,
                response.StatusCode);
        }

        using var rejectedResponse = await SendLoginAsync(
            client,
            "also-invalid",
            "198.51.100.99");

        Assert.Equal(
            HttpStatusCode.TooManyRequests,
            rejectedResponse.StatusCode);
    }

    private static async Task<HttpResponseMessage> SendLoginAsync(
        HttpClient client,
        string? cfConnectingIp,
        string? forwardedFor = null)
    {
        var request = new HttpRequestMessage(
            HttpMethod.Post,
            "/api/auth/login")
        {
            Content = JsonContent.Create(new { })
        };

        if (cfConnectingIp != null)
        {
            request.Headers.TryAddWithoutValidation(
                "CF-Connecting-IP",
                cfConnectingIp);
        }

        if (forwardedFor != null)
        {
            request.Headers.TryAddWithoutValidation(
                "X-Forwarded-For",
                forwardedFor);
        }

        return await client.SendAsync(request);
    }
}
