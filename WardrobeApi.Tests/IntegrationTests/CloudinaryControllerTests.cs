using FluentAssertions;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Json;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Security.Claims;
using System.Text.Json;
using WardrobeApi.Tests.TestHelpers;

namespace WardrobeApi.Tests.IntegrationTests;

public class CloudinaryControllerTests
    : IClassFixture<CustomWebApplicationFactory>
{
    private readonly HttpClient _client;
    private readonly CustomWebApplicationFactory _factory;

    public CloudinaryControllerTests(
        CustomWebApplicationFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task UploadSignature_WithoutToken_ReturnsUnauthorized()
    {
        var response = await _client.PostAsync(
            "/api/cloudinary/upload-signature",
            null);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task UploadSignature_WithAuthenticatedUser_ReturnsUserScopedSignature()
    {
        // Arrange: Register and authenticate a real test user.
        var (token, _) = await AuthTestHelper.RegisterAndLoginAsync(
            _client,
            _factory);

        AuthTestHelper.UseToken(_client, token);

        // Read the authenticated user's ID from the JWT.
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(token);

        var userId = jwt.Claims.FirstOrDefault(c =>
            c.Type == "sub" ||
            c.Type == "nameid" ||
            c.Type == ClaimTypes.NameIdentifier)?.Value;

        userId.Should().NotBeNullOrWhiteSpace();

        // Act
        var response = await _client.PostAsync(
            "/api/cloudinary/upload-signature",
            null);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var json = await response.Content.ReadFromJsonAsync<JsonElement>();

        json.GetProperty("cloudName").GetString()
            .Should().Be("avb2kr31");

        json.GetProperty("apiKey").GetString()
            .Should().Be("test-api-key");

        json.GetProperty("uploadUrl").GetString()
            .Should().Be(
                "https://api.cloudinary.com/v1_1/avb2kr31/image/upload");

        json.GetProperty("timestamp").GetInt64()
            .Should().BeGreaterThan(0);

        json.GetProperty("signature").GetString()
            .Should().NotBeNullOrWhiteSpace();

        json.TryGetProperty("apiSecret", out _)
            .Should().BeFalse();

        json.GetProperty("allowedFormats").GetString()
            .Should().Be("jpg,jpeg,png,webp");

        json.GetProperty("overwrite").GetBoolean()
            .Should().BeFalse();

        // Verify that the public ID belongs to this authenticated user.
        var publicId = json.GetProperty("publicId").GetString();

        publicId.Should().NotBeNullOrWhiteSpace();
        publicId!.Should().StartWith($"wardrobe/{userId}/");

        var parts = publicId.Split('/');

        parts.Should().HaveCount(3);

        Guid.TryParseExact(parts[2], "N", out _)
            .Should().BeTrue();
    }

    [Fact]
    public async Task UploadSignature_MatchesCloudinarySigningRules()
    {
        var (token, _) = await AuthTestHelper.RegisterAndLoginAsync(
            _client, _factory);

        AuthTestHelper.UseToken(_client, token);

        var response = await _client.PostAsync(
            "/api/cloudinary/upload-signature", null);

        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var json = await response.Content
            .ReadFromJsonAsync<JsonElement>();

        var timestamp = json.GetProperty("timestamp").GetInt64();
        var publicId = json.GetProperty("publicId").GetString();

        var assetFolder = json.GetProperty("assetFolder").GetString();

        assetFolder.Should().Be(
            string.Join('/', publicId!.Split('/').Take(2)));

        var serializedParameters =
            $"allowed_formats=jpg,jpeg,png,webp" +
            $"&asset_folder={assetFolder}" +
            $"&overwrite=false" +
            $"&public_id={publicId}" +
            $"&timestamp={timestamp.ToString(CultureInfo.InvariantCulture)}";

        // Independently reproduce Cloudinary's default SHA-1 signature.
        var input = Encoding.UTF8.GetBytes(
            serializedParameters + "test-api-secret");

        var expectedSignature = Convert.ToHexString(
            SHA1.HashData(input)).ToLowerInvariant();

        json.GetProperty("signature").GetString()
            .Should().Be(expectedSignature);

        json.GetProperty("overwrite").GetBoolean()
            .Should().BeFalse();
    }

    [Fact]
    public async Task UploadSignature_ExceedingRateLimit_ReturnsTooManyRequests()
    {
        // Arrange: Create a factory with rate limiting enabled.
        using var factory = new CustomWebApplicationFactory
        {
            EnableRateLimiting = true
        };

        using var client = factory.CreateClient();

        var (token, _) = await AuthTestHelper.RegisterAndLoginAsync(
            client,
            factory);

        AuthTestHelper.UseToken(client, token);

        // Act: Send 10 requests within the configured window.
        for (var i = 0; i < 10; i++)
        {
            var response = await client.PostAsync(
                "/api/cloudinary/upload-signature",
                null);

            response.StatusCode.Should().Be(HttpStatusCode.OK);
        }

        // The 11th request should exceed the limit.
        var limitedResponse = await client.PostAsync(
            "/api/cloudinary/upload-signature",
            null);

        // Assert
        limitedResponse.StatusCode.Should()
            .Be(HttpStatusCode.TooManyRequests);
    }
}
