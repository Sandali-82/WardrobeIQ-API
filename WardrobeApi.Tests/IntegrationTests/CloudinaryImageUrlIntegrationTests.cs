using FluentAssertions;
using MongoDB.Bson;
using MongoDB.Driver;
using Microsoft.Extensions.DependencyInjection;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using WardrobeApi.Models;
using WardrobeApi.Services;
using WardrobeApi.Tests.TestHelpers;

namespace WardrobeApi.Tests.IntegrationTests;

public class CloudinaryImageUrlIntegrationTests
    : IClassFixture<CustomWebApplicationFactory>
{
    private readonly HttpClient _client;
    private readonly CustomWebApplicationFactory _factory;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private const string LegacyImageUrl =
        "https://res.cloudinary.com/avb2kr31/image/upload/" +
        "v1234567890/old-demo-image.jpg";

    public CloudinaryImageUrlIntegrationTests(
        CustomWebApplicationFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    private async Task<(string Token, string UserId)> AuthenticateAsync()
    {
        var (token, _) = await AuthTestHelper.RegisterAndLoginAsync(
            _client, _factory);

        AuthTestHelper.UseToken(_client, token);

        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(token);

        return (token, jwt.Subject);
    }

    private static object CreateRequest(string imageUrl) => new
    {
        name = "Test Clothing Item",
        imageUrl,
        category = "top",
        color = "black",
        season = "all-season",
        tags = Array.Empty<string>()
    };

    private async Task<string> SeedLegacyItemAsync(string userId)
    {
        var item = new ClothingItem
        {
            Id = ObjectId.GenerateNewId().ToString(),
            UserId = userId,
            Name = "Legacy Demo Item",
            ImageUrl = LegacyImageUrl,
            Category = "top",
            Color = "black",
            Season = "all-season"
        };

        using var scope = _factory.Services.CreateScope();

        var db = scope.ServiceProvider
            .GetRequiredService<MongoDbContext>();

        await db.ClothingItems.InsertOneAsync(item);

        return item.Id;
    }

    [Fact]
    public async Task Create_WithValidUserScopedCloudinaryUrl_ReturnsCreated()
    {
        var (token, _) = await AuthenticateAsync();

        var imageUrl = AuthTestHelper.CreateCloudinaryImageUrl(token);

        var response = await _client.PostAsJsonAsync(
            "/api/clothingitem", CreateRequest(imageUrl));

        response.StatusCode.Should().Be(HttpStatusCode.Created);

        var body = await response.Content
            .ReadFromJsonAsync<JsonElement>(JsonOptions);

        body.GetProperty("imageUrl").GetString().Should().Be(imageUrl);
    }

    [Fact]
    public async Task Create_WithExternalImageUrl_ReturnsBadRequest()
    {
        await AuthenticateAsync();

        var response = await _client.PostAsJsonAsync(
            "/api/clothingitem",
            CreateRequest("https://example.com/image.jpg"));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Create_WithCloudinaryLookalikeHost_ReturnsBadRequest()
    {
        var (token, _) = await AuthenticateAsync();

        var validUrl = AuthTestHelper.CreateCloudinaryImageUrl(token);

        var invalidUrl = validUrl.Replace(
            "res.cloudinary.com",
            "res.cloudinary.com.evil.com",
            StringComparison.Ordinal);

        var response = await _client.PostAsJsonAsync(
            "/api/clothingitem", CreateRequest(invalidUrl));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Create_WithWrongCloudName_ReturnsBadRequest()
    {
        var (token, _) = await AuthenticateAsync();

        var validUrl = AuthTestHelper.CreateCloudinaryImageUrl(token);

        var invalidUrl = validUrl.Replace(
            "/avb2kr31/image/upload/",
            "/another-cloud/image/upload/",
            StringComparison.Ordinal);

        var response = await _client.PostAsJsonAsync(
            "/api/clothingitem", CreateRequest(invalidUrl));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Create_WithAnotherUsersFolder_ReturnsBadRequest()
    {
        var (token, userId) = await AuthenticateAsync();

        var validUrl = AuthTestHelper.CreateCloudinaryImageUrl(token);

        var invalidUrl = validUrl.Replace(
            $"/wardrobe/{userId}/",
            "/wardrobe/another-user/",
            StringComparison.Ordinal);

        var response = await _client.PostAsJsonAsync(
            "/api/clothingitem", CreateRequest(invalidUrl));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Update_WithUnchangedLegacyImageUrl_ReturnsNoContent()
    {
        var (_, userId) = await AuthenticateAsync();

        var itemId = await SeedLegacyItemAsync(userId);

        var request = CreateRequest(LegacyImageUrl);

        var response = await _client.PutAsJsonAsync(
            $"/api/clothingitem/{itemId}", request);

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Update_WithChangedExternalImageUrl_ReturnsBadRequest()
    {
        var (_, userId) = await AuthenticateAsync();

        var itemId = await SeedLegacyItemAsync(userId);

        var response = await _client.PutAsJsonAsync(
            $"/api/clothingitem/{itemId}",
            CreateRequest("https://example.com/new-image.jpg"));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // Verify that the rejected request did not modify the old image URL.
        var getResponse = await _client.GetAsync(
            $"/api/clothingitem/{itemId}");

        var body = await getResponse.Content
            .ReadFromJsonAsync<JsonElement>(JsonOptions);

        body.GetProperty("imageUrl").GetString()
            .Should().Be(LegacyImageUrl);
    }
}

