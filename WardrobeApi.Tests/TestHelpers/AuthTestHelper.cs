using System.Net.Http.Json;
using System.Text.Json;

namespace WardrobeApi.Tests.TestHelpers;

// Full register -> confirm -> login flow, reused by every integration test
// class that needs an authenticated user. Goes through the *real* flow
// (rather than inserting a pre-confirmed user directly into Mongo) so it
// doubles as extra coverage of the auth pipeline every time it's used.
public static class AuthTestHelper
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public static async Task<(string Token, string Email)> RegisterAndLoginAsync(
        HttpClient client, CustomWebApplicationFactory factory, string? name = null)
    {
        var email = $"test_{Guid.NewGuid():N}@example.com";
        const string password = "password123";

        await client.PostAsJsonAsync("/api/auth/register",
            new { name = name ?? "Test User", email, password });

        // Pull the confirmation link the fake email service captured
        // instead of a real inbox, and hit it exactly like a browser
        // would - this flips EmailConfirmed to true server-side.
        var confirmLink = factory.FakeEmailService.SentEmails.Last(e => e.ToEmail == email).ConfirmLink;
        var confirmPathAndQuery = new Uri(confirmLink).PathAndQuery;
        await client.GetAsync(confirmPathAndQuery);

        var loginResponse = await client.PostAsJsonAsync("/api/auth/login", new { email, password });
        var body = await loginResponse.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        var token = body.GetProperty("token").GetString()!;

        return (token, email);
    }

    public static void UseToken(HttpClient client, string token)
    {
        client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
    }
}
