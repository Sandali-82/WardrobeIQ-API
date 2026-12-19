using System.IdentityModel.Tokens.Jwt;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;

namespace WardrobeApi.Tests.TestHelpers;

// Full register -> confirm -> login flow, reused by every integration test
// class that needs an authenticated user.
public static class AuthTestHelper
{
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

        var confirmLink = factory.FakeEmailService.SentEmails
            .Last(e => e.ToEmail == email).ConfirmLink;

        var confirmPathAndQuery = new Uri(confirmLink).PathAndQuery;

        await client.GetAsync(confirmPathAndQuery);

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

    // Generates a test Cloudinary delivery URL scoped to the
    // authenticated user in the supplied JWT.
    // No real Cloudinary upload is performed by integration tests.
    public static string CreateCloudinaryImageUrl(
        string token,
        string extension = "jpg")
    {
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(token);

        var userId = jwt.Subject;

        if (string.IsNullOrWhiteSpace(userId))
        {
            userId = jwt.Claims.FirstOrDefault(c =>
                c.Type == ClaimTypes.NameIdentifier ||
                c.Type == "nameid")?.Value;
        }

        if (string.IsNullOrWhiteSpace(userId))
        {
            throw new InvalidOperationException(
                "The test JWT does not contain a user ID.");
        }

        return
            $"https://res.cloudinary.com/avb2kr31/image/upload/" +
            $"wardrobe/{userId}/{Guid.NewGuid():N}.{extension}";
    }
}
