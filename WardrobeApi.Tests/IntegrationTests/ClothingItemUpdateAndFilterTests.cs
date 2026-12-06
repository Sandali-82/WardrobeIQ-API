using FluentAssertions;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using WardrobeApi.Tests.TestHelpers;

namespace WardrobeApi.Tests.IntegrationTests;

// Fills the gaps in ClothingItemControllerTests: Update (PUT) and the
// color / combined filters. Every test registers its own user, so each
// test starts with an empty wardrobe.
public class ClothingItemUpdateAndFilterTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly HttpClient _client;
    private readonly CustomWebApplicationFactory _factory;
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    public ClothingItemUpdateAndFilterTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    private async Task<string> AuthenticateAsync()
    {
        var (token, _) = await AuthTestHelper.RegisterAndLoginAsync(_client, _factory);
        AuthTestHelper.UseToken(_client, token);
        return token;
    }

    private async Task<string> CreateItemAsync(string name, string category, string color)
    {
        var response = await _client.PostAsJsonAsync("/api/clothingitem", new
        {
            name,
            imageUrl = "https://example.com/x.jpg",
            category,
            color
        });
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        return body.GetProperty("id").GetString()!;
    }

    private static object UpdateBody(string name) => new
    {
        name,
        imageUrl = "https://example.com/new.jpg",
        category = "outerwear",
        color = "red",
        season = "winter",
        tags = new[] { "formal" }
    };

    // ---------- Update (PUT) ----------

    [Fact]
    public async Task Update_OwnItem_ReturnsNoContentAndPersistsChanges()
    {
        await AuthenticateAsync();
        var id = await CreateItemAsync("Old Name", "top", "blue");

        var updateResponse = await _client.PutAsJsonAsync($"/api/clothingitem/{id}", UpdateBody("New Name"));
        var getResponse = await _client.GetAsync($"/api/clothingitem/{id}");

        updateResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);
        var body = await getResponse.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        body.GetProperty("name").GetString().Should().Be("New Name");
        body.GetProperty("category").GetString().Should().Be("outerwear");
    }

    [Fact]
    public async Task Update_AnotherUsersItem_ReturnsNotFoundAndLeavesItemUnchanged()
    {
        var tokenA = await AuthenticateAsync();
        var id = await CreateItemAsync("Original", "top", "blue");

        var (tokenB, _) = await AuthTestHelper.RegisterAndLoginAsync(_client, _factory);
        AuthTestHelper.UseToken(_client, tokenB);
        var updateResponse = await _client.PutAsJsonAsync($"/api/clothingitem/{id}", UpdateBody("Hijacked"));

        AuthTestHelper.UseToken(_client, tokenA);
        var getResponse = await _client.GetAsync($"/api/clothingitem/{id}");
        var body = await getResponse.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);

        updateResponse.StatusCode.Should().Be(HttpStatusCode.NotFound);
        body.GetProperty("name").GetString().Should().Be("Original");
    }

    [Fact]
    public async Task Update_NonExistentId_ReturnsNotFound()
    {
        await AuthenticateAsync();

        var response = await _client.PutAsJsonAsync(
            "/api/clothingitem/000000000000000000000000", UpdateBody("Ghost"));

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Update_WithoutAuthToken_ReturnsUnauthorized()
    {
        var response = await _client.PutAsJsonAsync(
            "/api/clothingitem/000000000000000000000000", UpdateBody("X"));

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    // ---------- Filters ----------

    [Fact]
    public async Task GetAll_FilteredByColor_ReturnsOnlyMatchingItems()
    {
        await AuthenticateAsync();
        await CreateItemAsync("Blue Shirt", "top", "blue");
        await CreateItemAsync("Red Shirt", "top", "red");

        var response = await _client.GetAsync("/api/clothingitem?color=blue");
        var items = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);

        items.GetArrayLength().Should().Be(1);
        items[0].GetProperty("color").GetString().Should().Be("blue");
    }

    [Fact]
    public async Task GetAll_FilteredByCategoryAndColor_ReturnsOnlyItemsMatchingBoth()
    {
        await AuthenticateAsync();
        await CreateItemAsync("Blue Top", "top", "blue");
        await CreateItemAsync("Red Top", "top", "red");
        await CreateItemAsync("Blue Jeans", "bottom", "blue");

        var response = await _client.GetAsync("/api/clothingitem?category=top&color=blue");
        var items = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);

        items.GetArrayLength().Should().Be(1);
        items[0].GetProperty("name").GetString().Should().Be("Blue Top");
    }

    [Fact]
    public async Task GetAll_FilterWithNoMatches_ReturnsEmptyList()
    {
        await AuthenticateAsync();
        await CreateItemAsync("Blue Shirt", "top", "blue");

        var response = await _client.GetAsync("/api/clothingitem?color=purple");
        var items = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        items.GetArrayLength().Should().Be(0);
    }
}
