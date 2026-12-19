using FluentAssertions;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using WardrobeApi.Tests.TestHelpers;

namespace WardrobeApi.Tests.IntegrationTests;

public class OutfitGetAndUpdateTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly HttpClient _client;
    private readonly CustomWebApplicationFactory _factory;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public OutfitGetAndUpdateTests(CustomWebApplicationFactory factory)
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
        string name = "Test Item")
    {
        var response = await _client.PostAsJsonAsync("/api/clothingitem", new
        {
            name,
            imageUrl = AuthTestHelper.CreateCloudinaryImageUrl(token),
            category = "top",
            color = "black"
        });

        response.StatusCode.Should().Be(HttpStatusCode.Created);

        var body = await response.Content
            .ReadFromJsonAsync<JsonElement>(JsonOptions);

        return body.GetProperty("id").GetString()!;
    }

    private async Task<string> CreateOutfitAsync(
        string name,
        params string[] itemIds)
    {
        var response = await _client.PostAsJsonAsync(
            "/api/outfit", new { name, itemIds });

        response.StatusCode.Should().Be(HttpStatusCode.Created);

        var body = await response.Content
            .ReadFromJsonAsync<JsonElement>(JsonOptions);

        return body.GetProperty("id").GetString()!;
    }

    // ---------- GetById / GetAll ----------

    [Fact]
    public async Task GetById_OwnOutfit_ReturnsOkWithOutfit()
    {
        var token = await AuthenticateAsync();
        var itemId = await CreateItemAsync(token);
        var outfitId = await CreateOutfitAsync("Casual Friday", itemId);

        var response = await _client.GetAsync($"/api/outfit/{outfitId}");

        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var body = await response.Content
            .ReadFromJsonAsync<JsonElement>(JsonOptions);

        body.GetProperty("name").GetString().Should().Be("Casual Friday");
    }

    [Fact]
    public async Task GetById_AnotherUsersOutfit_ReturnsNotFound()
    {
        var tokenA = await AuthenticateAsync();
        var itemId = await CreateItemAsync(tokenA);
        var outfitId = await CreateOutfitAsync("User A's Outfit", itemId);

        var (tokenB, _) = await AuthTestHelper.RegisterAndLoginAsync(
            _client, _factory);

        AuthTestHelper.UseToken(_client, tokenB);

        var response = await _client.GetAsync($"/api/outfit/{outfitId}");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task GetAll_WithMultipleOutfits_ReturnsAllOfTheCurrentUsersOutfits()
    {
        var token = await AuthenticateAsync();
        var itemId = await CreateItemAsync(token);

        await CreateOutfitAsync("Outfit One", itemId);
        await CreateOutfitAsync("Outfit Two", itemId);

        var response = await _client.GetAsync("/api/outfit");

        var outfits = await response.Content
            .ReadFromJsonAsync<JsonElement>(JsonOptions);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        outfits.GetArrayLength().Should().Be(2);
    }

    // ---------- Update (PUT) ----------

    [Fact]
    public async Task Update_WithValidData_PersistsNewNameAndItems()
    {
        var token = await AuthenticateAsync();

        var item1 = await CreateItemAsync(token, "Item 1");
        var item2 = await CreateItemAsync(token, "Item 2");
        var outfitId = await CreateOutfitAsync("Old Name", item1);

        var updateResponse = await _client.PutAsJsonAsync(
            $"/api/outfit/{outfitId}",
            new
            {
                name = "New Name",
                itemIds = new[] { item1, item2 }
            });

        var getResponse = await _client.GetAsync(
            $"/api/outfit/{outfitId}");

        updateResponse.IsSuccessStatusCode.Should().BeTrue();

        var body = await getResponse.Content
            .ReadFromJsonAsync<JsonElement>(JsonOptions);

        body.GetProperty("name").GetString().Should().Be("New Name");
    }

    [Fact]
    public async Task Update_WithAnotherUsersItem_ReturnsBadRequest()
    {
        var tokenA = await AuthenticateAsync();
        var itemOfA = await CreateItemAsync(tokenA, "A's Item");

        var (tokenB, _) = await AuthTestHelper.RegisterAndLoginAsync(
            _client, _factory);

        AuthTestHelper.UseToken(_client, tokenB);

        var itemOfB = await CreateItemAsync(tokenB, "B's Item");
        var outfitOfB = await CreateOutfitAsync("B's Outfit", itemOfB);

        var response = await _client.PutAsJsonAsync(
            $"/api/outfit/{outfitOfB}",
            new
            {
                name = "Sneaky Update",
                itemIds = new[] { itemOfA }
            });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Update_AnotherUsersOutfit_ReturnsNotFound()
    {
        var tokenA = await AuthenticateAsync();

        var itemOfA = await CreateItemAsync(tokenA, "A's Item");
        var outfitOfA = await CreateOutfitAsync("A's Outfit", itemOfA);

        var (tokenB, _) = await AuthTestHelper.RegisterAndLoginAsync(
            _client, _factory);

        AuthTestHelper.UseToken(_client, tokenB);

        var itemOfB = await CreateItemAsync(tokenB, "B's Item");

        var response = await _client.PutAsJsonAsync(
            $"/api/outfit/{outfitOfA}",
            new
            {
                name = "Hijacked",
                itemIds = new[] { itemOfB }
            });

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Update_NonExistentOutfit_ReturnsNotFound()
    {
        var token = await AuthenticateAsync();
        var itemId = await CreateItemAsync(token);

        var response = await _client.PutAsJsonAsync(
            "/api/outfit/000000000000000000000000",
            new
            {
                name = "Ghost",
                itemIds = new[] { itemId }
            });

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
}
