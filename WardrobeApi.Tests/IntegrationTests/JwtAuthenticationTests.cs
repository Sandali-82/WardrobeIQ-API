
using FluentAssertions;
using Microsoft.IdentityModel.Tokens;
using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using WardrobeApi.Tests.TestHelpers;

namespace WardrobeApi.Tests.IntegrationTests;

// Tests JWT signature, issuer, audience, expiry and TokenVersion validation.
// Valid tokens are built using real claims from a registered and confirmed user.
public class JwtAuthenticationTests : IClassFixture<CustomWebApplicationFactory>
{
    private const string TestKey = "test-signing-key-not-for-real-use-1234567890";
    private const string Issuer = "WardrobeApi";
    private const string Audience = "WardrobeApiUsers";
    private const string ProtectedUrl = "/api/clothingitem";

    private readonly HttpClient _client;
    private readonly CustomWebApplicationFactory _factory;

    public JwtAuthenticationTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    // Builds a JWT using the test signing configuration.
    // Claims must be supplied so tests do not accidentally pass for
    // the wrong reason because of missing TokenVersion claims.
    private static string BuildToken(
        IEnumerable<Claim> claims,
        string key = TestKey,
        string issuer = Issuer,
        string audience = Audience,
        DateTime? expires = null)
    {
        var credentials = new SigningCredentials(
            new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)),
            SecurityAlgorithms.HmacSha256);

        var token = new JwtSecurityToken(
            issuer: issuer,
            audience: audience,
            claims: claims,
            expires: expires ?? DateTime.UtcNow.AddHours(1),
            signingCredentials: credentials);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    // Gets valid claims from an actual registered, confirmed and logged-in user.
    private async Task<List<Claim>> GetRealClaimsAsync()
    {
        var (realToken, _) = await AuthTestHelper.RegisterAndLoginAsync(
            _client,
            _factory);

        var reserved = new[] { "exp", "iss", "aud", "nbf", "iat" };

        return new JwtSecurityTokenHandler()
            .ReadJwtToken(realToken)
            .Claims
            .Where(c => !reserved.Contains(c.Type))
            .ToList();
    }

    // Replaces the TokenVersion claim while preserving all other claims.
    private static List<Claim> WithTokenVersion(
        IEnumerable<Claim> claims,
        string version)
    {
        var updatedClaims = claims
            .Where(c => c.Type != "tv")
            .ToList();

        updatedClaims.Add(new Claim("tv", version));

        return updatedClaims;
    }

    private Task<HttpResponseMessage> GetProtectedAsync(
        string token,
        string scheme = "Bearer")
    {
        var request = new HttpRequestMessage(HttpMethod.Get, ProtectedUrl);

        request.Headers.Authorization =
            new AuthenticationHeaderValue(scheme, token);

        return _client.SendAsync(request);
    }

    // ---------- Valid token control tests ----------

    [Fact]
    public async Task ValidToken_BuiltWithTestSettings_PassesAuthentication()
    {
        var claims = await GetRealClaimsAsync();

        // Re-sign real user claims using the test key, issuer and audience.
        var testToken = BuildToken(claims: claims);

        var response = await GetProtectedAsync(testToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task ValidToken_WithClaimsCopiedFromARealLogin_IsAcceptedEndToEnd()
    {
        var (realToken, _) = await AuthTestHelper.RegisterAndLoginAsync(
            _client,
            _factory);

        var response = await GetProtectedAsync(realToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    // ---------- Standard JWT validation tests ----------

    [Fact]
    public async Task ExpiredToken_ReturnsUnauthorized()
    {
        var claims = await GetRealClaimsAsync();

        var token = BuildToken(
            claims: claims,
            expires: DateTime.UtcNow.AddHours(-1));

        var response = await GetProtectedAsync(token);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task TokenSignedWithDifferentKey_ReturnsUnauthorized()
    {
        var claims = await GetRealClaimsAsync();

        var token = BuildToken(
            claims: claims,
            key: "a-completely-different-signing-key-1234567890");

        var response = await GetProtectedAsync(token);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task TokenWithWrongIssuer_ReturnsUnauthorized()
    {
        var claims = await GetRealClaimsAsync();

        var token = BuildToken(
            claims: claims,
            issuer: "SomeOtherIssuer");

        var response = await GetProtectedAsync(token);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task TokenWithWrongAudience_ReturnsUnauthorized()
    {
        var claims = await GetRealClaimsAsync();

        var token = BuildToken(
            claims: claims,
            audience: "SomeOtherAudience");

        var response = await GetProtectedAsync(token);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task RealToken_WithTamperedSignature_ReturnsUnauthorized()
    {
        var (realToken, _) = await AuthTestHelper.RegisterAndLoginAsync(
            _client,
            _factory);

        var parts = realToken.Split('.');

        var tamperedSignature =
            (parts[2][0] == 'A' ? 'B' : 'A') + parts[2][1..];

        var tampered =
            $"{parts[0]}.{parts[1]}.{tamperedSignature}";

        var response = await GetProtectedAsync(tampered);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task MalformedToken_ReturnsUnauthorized()
    {
        var response = await GetProtectedAsync("this-is-not-a-jwt");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task ValidTokenSentWithWrongAuthScheme_ReturnsUnauthorized()
    {
        var claims = await GetRealClaimsAsync();
        var token = BuildToken(claims: claims);

        var response = await GetProtectedAsync(token, scheme: "Basic");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    // ---------- TokenVersion validation tests ----------

    [Fact]
    public async Task TokenWithoutTokenVersionClaim_ReturnsUnauthorized()
    {
        var claims = await GetRealClaimsAsync();

        claims.RemoveAll(c => c.Type == "tv");

        var token = BuildToken(claims: claims);

        var response = await GetProtectedAsync(token);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task TokenWithMismatchedVersion_ReturnsUnauthorized()
    {
        var claims = await GetRealClaimsAsync();

        var realVersion = int.Parse(
            claims.First(c => c.Type == "tv").Value,
            CultureInfo.InvariantCulture);

        var mismatchedVersion = checked(realVersion + 1);

        var updatedClaims = WithTokenVersion(
            claims,
            mismatchedVersion.ToString(CultureInfo.InvariantCulture));

        var token = BuildToken(claims: updatedClaims);

        var response = await GetProtectedAsync(token);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task TokenForNonExistentUser_ReturnsUnauthorized()
    {
        var claims = new[]
        {
            new Claim(
                JwtRegisteredClaimNames.Sub,
                "000000000000000000000000"),

            new Claim("tv", "0")
        };

        var token = BuildToken(claims: claims);

        var response = await GetProtectedAsync(token);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("-1")]
    [InlineData("")]
    [InlineData("1.5")]
    [InlineData("+0")]
    [InlineData(" 0")]
    public async Task TokenWithInvalidTokenVersion_ReturnsUnauthorized(
        string invalidVersion)
    {
        var claims = await GetRealClaimsAsync();

        var updatedClaims = WithTokenVersion(
            claims,
            invalidVersion);

        var token = BuildToken(claims: updatedClaims);

        var response = await GetProtectedAsync(token);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    // ---------- Password change token invalidation ----------

    [Fact]
    public async Task OldToken_AfterPasswordChange_IsRejectedAndNewTokenWorks()
    {
        // Arrange: register, confirm and login.
        var (oldToken, _) = await AuthTestHelper.RegisterAndLoginAsync(
            _client,
            _factory);

        // The old token should initially work.
        using var initialResponse = await GetProtectedAsync(oldToken);

        initialResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        // Act: change the password using the old token.
        using var changeRequest = new HttpRequestMessage(
            HttpMethod.Put,
            "/api/auth/change-password")
        {
            Content = JsonContent.Create(new
            {
                currentPassword = AuthTestHelper.TestPassword,
                newPassword = "new-password-123"
            })
        };

        changeRequest.Headers.Authorization =
            new AuthenticationHeaderValue("Bearer", oldToken);

        using var changeResponse = await _client.SendAsync(changeRequest);

        changeResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        var body = await changeResponse.Content
            .ReadFromJsonAsync<JsonElement>();

        var newToken = body.GetProperty("token").GetString();

        newToken.Should().NotBeNullOrWhiteSpace();

        // Assert: the old token must now be rejected.
        using var oldTokenResponse = await GetProtectedAsync(oldToken);

        oldTokenResponse.StatusCode.Should()
            .Be(HttpStatusCode.Unauthorized);

        // Assert: the newly issued token must work.
        using var newTokenResponse = await GetProtectedAsync(newToken!);

        newTokenResponse.StatusCode.Should()
            .Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task OldToken_AfterPasswordReset_IsRejectedAndNewTokenWorks()
    {
        // Arrange: Register, confirm and login.
        var (oldToken, email) = await AuthTestHelper.RegisterAndLoginAsync(
            _client,
            _factory);

        // Verify that the old token initially works.
        using var initialResponse = await GetProtectedAsync(oldToken);

        initialResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        // Request password reset.
        var forgotResponse = await _client.PostAsJsonAsync(
            "/api/auth/forgot-password",
            new { email });

        forgotResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        // Retrieve the reset link captured by FakeEmailService.
        var resetLink = _factory.FakeEmailService.SentResetEmails
            .Last(e => e.ToEmail == email)
            .ResetLink;

        var resetToken = System.Web.HttpUtility.ParseQueryString(
            new Uri(resetLink).Query)["token"];

        resetToken.Should().NotBeNullOrWhiteSpace();

        // Reset the password.
        const string newPassword = "reset-password-123";

        using var resetResponse = await _client.PostAsJsonAsync(
            "/api/auth/reset-password",
            new
            {
                email,
                token = resetToken,
                newPassword
            });

        resetResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);

        // Old JWT must now be rejected.
        using var oldTokenResponse = await GetProtectedAsync(oldToken);

        oldTokenResponse.StatusCode.Should()
            .Be(HttpStatusCode.Unauthorized);

        // Login with the new password.
        using var loginResponse = await _client.PostAsJsonAsync(
            "/api/auth/login",
            new
            {
                email,
                password = newPassword
            });

        loginResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        var loginBody = await loginResponse.Content
            .ReadFromJsonAsync<JsonElement>();

        var newToken = loginBody.GetProperty("token").GetString();

        newToken.Should().NotBeNullOrWhiteSpace();

        // New JWT must work.
        using var newTokenResponse = await GetProtectedAsync(newToken!);

        newTokenResponse.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task OldToken_AfterEmailChange_IsRejectedAndNewTokenWorks()
    {
        // Arrange: Register, confirm and login.
        var (oldToken, oldEmail) = await AuthTestHelper.RegisterAndLoginAsync(
            _client,
            _factory);

        var newEmail = $"changed_{Guid.NewGuid():N}@example.com";

        // Old token should initially work.
        using var initialResponse = await GetProtectedAsync(oldToken);

        initialResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        // Request email change using the current token.
        using var changeRequest = new HttpRequestMessage(
            HttpMethod.Post,
            "/api/auth/request-email-change")
        {
            Content = JsonContent.Create(new
            {
                newEmail,
                currentPassword = AuthTestHelper.TestPassword
            })
        };

        changeRequest.Headers.Authorization =
            new AuthenticationHeaderValue("Bearer", oldToken);

        using var changeResponse = await _client.SendAsync(changeRequest);

        changeResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        // Retrieve the confirmation link captured by FakeEmailService.
        var confirmLink = _factory.FakeEmailService.SentEmailChangeEmails
            .Last(e => e.ToEmail == newEmail)
            .ConfirmLink;

        var confirmUri = new Uri(confirmLink);

        var query = System.Web.HttpUtility.ParseQueryString(confirmUri.Query);

        var userId = query["userId"];
        var token = query["token"];

        userId.Should().NotBeNullOrWhiteSpace();
        token.Should().NotBeNullOrWhiteSpace();

        // GET should only display the confirmation page, not change the email.
        using var confirmationPageResponse = await _client.GetAsync(
            confirmUri.PathAndQuery);

        confirmationPageResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        // Old token should still work before the actual confirmation POST.
        using var beforeConfirmationResponse = await GetProtectedAsync(oldToken);

        beforeConfirmationResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        // Confirm the email change through POST.
        using var confirmationResponse = await _client.PostAsync(
            "/api/auth/confirm-email-change",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["userId"] = userId!,
                ["token"] = token!
            }));

        confirmationResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        // Old JWT must now be rejected.
        using var oldTokenResponse = await GetProtectedAsync(oldToken);

        oldTokenResponse.StatusCode.Should()
            .Be(HttpStatusCode.Unauthorized);

        // Login using the new email and the existing password.
        using var loginResponse = await _client.PostAsJsonAsync(
            "/api/auth/login",
            new
            {
                email = newEmail,
                password = AuthTestHelper.TestPassword
            });

        loginResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        var loginBody = await loginResponse.Content
            .ReadFromJsonAsync<JsonElement>();

        var newToken = loginBody.GetProperty("token").GetString();

        newToken.Should().NotBeNullOrWhiteSpace();

        // The new JWT should work.
        using var newTokenResponse = await GetProtectedAsync(newToken!);

        newTokenResponse.StatusCode.Should().Be(HttpStatusCode.OK);
    }
}
