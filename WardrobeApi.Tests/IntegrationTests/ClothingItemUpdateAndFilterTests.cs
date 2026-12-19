using FluentAssertions;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using WardrobeApi.Tests.TestHelpers;

namespace WardrobeApi.Tests.IntegrationTests;

public class ClothingItemUpdateAndFilterTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly HttpClient _client;
    private readonly CustomWebApplicationFactory _factory;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public ClothingItemUpdateAndFilterTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    private async Task<string> AuthenticateAsync()
    {
        var (token, _) = await AuthTestHelper.RegisterAndLoginAsync(
            _client, _factory);

        AuthTestHelper.UseToken(_client, token);
        return token;
    }

    private async Task<string> CreateItemAsync(
        string token,
        string name,
        string category,
        string color)
    {
        var response = await _client.PostAsJsonAsync("/api/clothingitem", new
        {
            name,
            imageUrl = AuthTestHelper.CreateCloudinaryImageUrl(token),
            category,
            color
        });

        response.StatusCode.Should().Be(HttpStatusCode.Created);

        var body = await response.Content
            .ReadFromJsonAsync<JsonElement>(JsonOptions);

        return body.GetProperty("id").GetString()!;
    }

    private static object UpdateBody(string name, string imageUrl) => new
    {
        name,
        imageUrl,
        category = "outerwear",
        color = "red",
        season = "winter",
        tags = new[] { "formal" }
    };

    [Fact]
    public async Task Update_OwnItem_ReturnsNoContentAndPersistsChanges()
    {
        var token = await AuthenticateAsync();

        var id = await CreateItemAsync(
            token, "Old Name", "top", "blue");

        var newImageUrl = AuthTestHelper.CreateCloudinaryImageUrl(token);

        var updateResponse = await _client.PutAsJsonAsync(
            $"/api/clothingitem/{id}",
            UpdateBody("New Name", newImageUrl));

        var getResponse = await _client.GetAsync(
            $"/api/clothingitem/{id}");

        updateResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var body = await getResponse.Content
            .ReadFromJsonAsync<JsonElement>(JsonOptions);

        body.GetProperty("name").GetString().Should().Be("New Name");
        body.GetProperty("category").GetString().Should().Be("outerwear");
        body.GetProperty("imageUrl").GetString().Should().Be(newImageUrl);
    }

    [Fact]
    public async Task Update_AnotherUsersItem_ReturnsNotFoundAndLeavesItemUnchanged()
    {
        var tokenA = await AuthenticateAsync();

        var id = await CreateItemAsync(
            tokenA, "Original", "top", "blue");

        var (tokenB, _) = await AuthTestHelper.RegisterAndLoginAsync(
            _client, _factory);

        AuthTestHelper.UseToken(_client, tokenB);

        var updateResponse = await _client.PutAsJsonAsync(
            $"/api/clothingitem/{id}",
            UpdateBody(
                "Hijacked",
                AuthTestHelper.CreateCloudinaryImageUrl(tokenB)));

        AuthTestHelper.UseToken(_client, tokenA);

        var getResponse = await _client.GetAsync(
            $"/api/clothingitem/{id}");

        var body = await getResponse.Content
            .ReadFromJsonAsync<JsonElement>(JsonOptions);

        updateResponse.StatusCode.Should().Be(HttpStatusCode.NotFound);
        body.GetProperty("name").GetString().Should().Be("Original");
    }

    [Fact]
    public async Task Update_NonExistentId_ReturnsNotFound()
    {
        var token = await AuthenticateAsync();

        var response = await _client.PutAsJsonAsync(
            "/api/clothingitem/000000000000000000000000",
            UpdateBody(
                "Ghost",
                AuthTestHelper.CreateCloudinaryImageUrl(token)));

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Update_WithoutAuthToken_ReturnsUnauthorized()
    {
        var response = await _client.PutAsJsonAsync(
            "/api/clothingitem/000000000000000000000000",
            UpdateBody("X", "https://example.com/x.jpg"));

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task GetAll_FilteredByColor_ReturnsOnlyMatchingItems()
    {
        var token = await AuthenticateAsync();

        await CreateItemAsync(token, "Blue Shirt", "top", "blue");
        await CreateItemAsync(token, "Red Shirt", "top", "red");

        var response = await _client.GetAsync(
            "/api/clothingitem?color=blue");

        var items = await response.Content
            .ReadFromJsonAsync<JsonElement>(JsonOptions);

        items.GetArrayLength().Should().Be(1);
        items[0].GetProperty("color").GetString().Should().Be("blue");
    }

    [Fact]
    public async Task GetAll_FilteredByCategoryAndColor_ReturnsOnlyItemsMatchingBoth()
    {
        var token = await AuthenticateAsync();

        await CreateItemAsync(token, "Blue Top", "top", "blue");
        await CreateItemAsync(token, "Red Top", "top", "red");
        await CreateItemAsync(token, "Blue Jeans", "bottom", "blue");

        var response = await _client.GetAsync(
            "/api/clothingitem?category=top&color=blue");

        var items = await response.Content
            .ReadFromJsonAsync<JsonElement>(JsonOptions);

        items.GetArrayLength().Should().Be(1);
        items[0].GetProperty("name").GetString().Should().Be("Blue Top");
    }

    [Fact]
    public async Task GetAll_FilterWithNoMatches_ReturnsEmptyList()
    {
        var token = await AuthenticateAsync();

        await CreateItemAsync(token, "Blue Shirt", "top", "blue");

        var response = await _client.GetAsync(
            "/api/clothingitem?color=purple");

        var items = await response.Content
            .ReadFromJsonAsync<JsonElement>(JsonOptions);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        items.GetArrayLength().Should().Be(0);
    }
}
