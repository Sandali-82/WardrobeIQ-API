
using FluentAssertions;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using WardrobeApi.Tests.TestHelpers;

namespace WardrobeApi.Tests.IntegrationTests;

public class OutfitControllerTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly HttpClient _client;
    private readonly CustomWebApplicationFactory _factory;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public OutfitControllerTests(CustomWebApplicationFactory factory)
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

    private async Task<string> CreateOwnedClothingItemAsync(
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

    [Fact]
    public async Task Create_WithOwnedItems_ReturnsCreatedWithOutfit()
    {
        var token = await AuthenticateAsync();
        var itemId = await CreateOwnedClothingItemAsync(token);

        var response = await _client.PostAsJsonAsync("/api/outfit",
            new { name = "Casual Friday", itemIds = new[] { itemId } });

        response.StatusCode.Should().Be(HttpStatusCode.Created);

        var body = await response.Content
            .ReadFromJsonAsync<JsonElement>(JsonOptions);

        body.GetProperty("name").GetString().Should().Be("Casual Friday");
    }

    [Fact]
    public async Task Create_WithEmptyItemIds_ReturnsBadRequest()
    {
        await AuthenticateAsync();

        var response = await _client.PostAsJsonAsync("/api/outfit",
            new { name = "Empty Outfit", itemIds = Array.Empty<string>() });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Create_ReferencingAnotherUsersItem_ReturnsBadRequest()
    {
        var tokenA = await AuthenticateAsync();
        var itemIdOwnedByUserA =
            await CreateOwnedClothingItemAsync(tokenA);

        var (tokenB, _) = await AuthTestHelper.RegisterAndLoginAsync(
            _client, _factory);

        AuthTestHelper.UseToken(_client, tokenB);

        var response = await _client.PostAsJsonAsync("/api/outfit",
            new
            {
                name = "Sneaky Outfit",
                itemIds = new[] { itemIdOwnedByUserA }
            });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Create_ReferencingNonExistentItemId_ReturnsBadRequest()
    {
        await AuthenticateAsync();

        var response = await _client.PostAsJsonAsync("/api/outfit",
            new
            {
                name = "Ghost Outfit",
                itemIds = new[] { "000000000000000000000000" }
            });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task GetAll_OnlyReturnsCurrentUsersOutfits()
    {
        var tokenA = await AuthenticateAsync();
        var itemId = await CreateOwnedClothingItemAsync(tokenA);

        await _client.PostAsJsonAsync("/api/outfit",
            new
            {
                name = "User A's Outfit",
                itemIds = new[] { itemId }
            });

        var (tokenB, _) = await AuthTestHelper.RegisterAndLoginAsync(
            _client, _factory);

        AuthTestHelper.UseToken(_client, tokenB);

        var response = await _client.GetAsync("/api/outfit");

        var outfits = await response.Content
            .ReadFromJsonAsync<JsonElement>(JsonOptions);

        outfits.GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task Delete_OwnOutfit_ReturnsNoContent()
    {
        var token = await AuthenticateAsync();
        var itemId = await CreateOwnedClothingItemAsync(token);

        var createResponse = await _client.PostAsJsonAsync("/api/outfit",
            new { name = "To Delete", itemIds = new[] { itemId } });

        createResponse.StatusCode.Should().Be(HttpStatusCode.Created);

        var created = await createResponse.Content
            .ReadFromJsonAsync<JsonElement>(JsonOptions);

        var outfitId = created.GetProperty("id").GetString();

        var deleteResponse = await _client.DeleteAsync(
            $"/api/outfit/{outfitId}");

        var getResponse = await _client.GetAsync(
            $"/api/outfit/{outfitId}");

        deleteResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);
        getResponse.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Delete_AnotherUsersOutfit_ReturnsNotFound()
    {
        var tokenA = await AuthenticateAsync();
        var itemId = await CreateOwnedClothingItemAsync(tokenA);

        var createResponse = await _client.PostAsJsonAsync("/api/outfit",
            new
            {
                name = "User A's Outfit",
                itemIds = new[] { itemId }
            });

        createResponse.StatusCode.Should().Be(HttpStatusCode.Created);

        var created = await createResponse.Content
            .ReadFromJsonAsync<JsonElement>(JsonOptions);

        var outfitId = created.GetProperty("id").GetString();

        var (tokenB, _) = await AuthTestHelper.RegisterAndLoginAsync(
            _client, _factory);

        AuthTestHelper.UseToken(_client, tokenB);

        var deleteResponse = await _client.DeleteAsync(
            $"/api/outfit/{outfitId}");

        deleteResponse.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Delete_OutfitLoggedInCalendar_AlsoRemovesTheWornLogEntry()
    {
        var token = await AuthenticateAsync();
        var itemId = await CreateOwnedClothingItemAsync(token);

        var createOutfitResponse = await _client.PostAsJsonAsync(
            "/api/outfit",
            new { name = "To Wear", itemIds = new[] { itemId } });

        createOutfitResponse.StatusCode.Should().Be(HttpStatusCode.Created);

        var outfit = await createOutfitResponse.Content
            .ReadFromJsonAsync<JsonElement>(JsonOptions);

        var outfitId = outfit.GetProperty("id").GetString();

        var today = DateTime.UtcNow.ToString("yyyy-MM-dd");

        await _client.PostAsJsonAsync("/api/wornlog",
            new { outfitId, dateWorn = today });

        await _client.DeleteAsync($"/api/outfit/{outfitId}");

        var wornLogsResponse = await _client.GetAsync(
            $"/api/wornlog?from={today}&to={today}");

        var wornLogs = await wornLogsResponse.Content
            .ReadFromJsonAsync<JsonElement>(JsonOptions);

        wornLogs.GetArrayLength().Should().Be(0);
    }
}
