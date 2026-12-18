using System.Net.Http.Json;
using System.Text.Json;

namespace WardrobeApi.Tests.TestHelpers;

// Full register -> confirm -> login flow, reused by every integration test
// class that needs an authenticated user.
public static class AuthTestHelper
{
    // Shared password used by all test users.
    public const string TestPassword = "password123";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public static async Task<(string Token, string Email)> RegisterAndLoginAsync(
        HttpClient client,
        CustomWebApplicationFactory factory,
        string? name = null)
    {
        var email = $"test_{Guid.NewGuid():N}@example.com";

        await client.PostAsJsonAsync("/api/auth/register",
            new
            {
                name = name ?? "Test User",
                email,
                password = TestPassword
            });

        // Pull the confirmation link captured by the fake email service.
        var confirmLink = factory.FakeEmailService.SentEmails
            .Last(e => e.ToEmail == email).ConfirmLink;

        var confirmPathAndQuery = new Uri(confirmLink).PathAndQuery;

        await client.GetAsync(confirmPathAndQuery);

        // Login using the same shared test password.
        var loginResponse = await client.PostAsJsonAsync(
            "/api/auth/login",
            new
            {
                email,
                password = TestPassword
            });

        var body = await loginResponse.Content
            .ReadFromJsonAsync<JsonElement>(JsonOptions);

        var token = body.GetProperty("token").GetString()!;

        return (token, email);
    }

    public static void UseToken(HttpClient client, string token)
    {
        client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue(
                "Bearer",
                token);
    }
}