using FluentAssertions;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using WardrobeApi.Tests.TestHelpers;

namespace WardrobeApi.Tests.IntegrationTests;

// Sends bad / expired / forged tokens to a protected endpoint and checks the
// API rejects them. Tokens are built by hand with the same key, issuer and
// audience that CustomWebApplicationFactory configures.
//
// IMPORTANT: ValidToken_BuiltWithTestSettings_IsAccepted is the control test.
// If it fails, the hand-built token doesn't match the app's validation setup
// and the "returns 401" tests below would pass for the wrong reason.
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

    private static string BuildToken(
        string key = TestKey,
        string issuer = Issuer,
        string audience = Audience,
        DateTime? expires = null,
        IEnumerable<Claim>? claims = null)
    {
        var credentials = new SigningCredentials(
            new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)),
            SecurityAlgorithms.HmacSha256);

        var token = new JwtSecurityToken(
            issuer: issuer,
            audience: audience,
            claims: claims ?? new[] { new Claim(JwtRegisteredClaimNames.Sub, "user-1") },
            expires: expires ?? DateTime.UtcNow.AddHours(1),
            signingCredentials: credentials);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private Task<HttpResponseMessage> GetProtectedAsync(string token, string scheme = "Bearer")
    {
        var request = new HttpRequestMessage(HttpMethod.Get, ProtectedUrl);
        request.Headers.Authorization = new AuthenticationHeaderValue(scheme, token);
        return _client.SendAsync(request);
    }

    [Fact]
    public async Task ValidToken_BuiltWithTestSettings_PassesAuthentication()
    {
        // Control test for the 401 tests below. The token has a made-up user
        // id and none of the extra claims the real JwtService adds, so the
        // endpoint itself may still fail afterwards. All this proves is that
        // key, issuer and audience are accepted, i.e. NOT a 401.
        var response = await GetProtectedAsync(BuildToken());

        response.StatusCode.Should().NotBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task ValidToken_WithClaimsCopiedFromARealLogin_IsAcceptedEndToEnd()
    {
        // Take the claims from a token the real app issued, and re-sign
        // them with a fresh expiry. Same claim shape as production, so the
        // endpoint can resolve the user and answer normally.
        var (realToken, _) = await AuthTestHelper.RegisterAndLoginAsync(_client, _factory);
        var realJwt = new JwtSecurityTokenHandler().ReadJwtToken(realToken);
        var reservedClaimTypes = new[] { "exp", "iss", "aud", "nbf", "iat" };
        var copiedClaims = realJwt.Claims.Where(c => !reservedClaimTypes.Contains(c.Type)).ToList();

        var response = await GetProtectedAsync(BuildToken(claims: copiedClaims));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task ExpiredToken_ReturnsUnauthorized()
    {
        // 1 hour in the past, comfortably outside the default 5 min clock skew.
        var token = BuildToken(expires: DateTime.UtcNow.AddHours(-1));

        var response = await GetProtectedAsync(token);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task TokenSignedWithDifferentKey_ReturnsUnauthorized()
    {
        var token = BuildToken(key: "a-completely-different-signing-key-1234567890");

        var response = await GetProtectedAsync(token);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task TokenWithWrongIssuer_ReturnsUnauthorized()
    {
        var response = await GetProtectedAsync(BuildToken(issuer: "SomeOtherIssuer"));

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task TokenWithWrongAudience_ReturnsUnauthorized()
    {
        var response = await GetProtectedAsync(BuildToken(audience: "SomeOtherAudience"));

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task RealToken_WithTamperedSignature_ReturnsUnauthorized()
    {
        var (realToken, _) = await AuthTestHelper.RegisterAndLoginAsync(_client, _factory);
        var parts = realToken.Split('.');
        // The first signature character carries 6 full bits, so changing it
        // always changes the decoded signature.
        var tamperedSignature = (parts[2][0] == 'A' ? 'B' : 'A') + parts[2][1..];
        var tampered = $"{parts[0]}.{parts[1]}.{tamperedSignature}";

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
        var response = await GetProtectedAsync(BuildToken(), scheme: "Basic");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}