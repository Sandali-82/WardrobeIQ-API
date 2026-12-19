using FluentAssertions;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using WardrobeApi.Tests.TestHelpers;

namespace WardrobeApi.Tests.IntegrationTests;

public class ClothingItemControllerTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly HttpClient _client;
    private readonly CustomWebApplicationFactory _factory;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public ClothingItemControllerTests(CustomWebApplicationFactory factory)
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

    [Fact]
    public async Task Create_WithValidData_ReturnsCreatedWithItem()
    {
        var token = await AuthenticateAsync();

        var request = new
        {
            name = "Blue T-Shirt",
            imageUrl = AuthTestHelper.CreateCloudinaryImageUrl(token),
            category = "top",
            color = "Blue",
            season = "summer",
            tags = new[] { "casual" }
        };

        var response = await _client.PostAsJsonAsync(
            "/api/clothingitem", request);

        response.StatusCode.Should().Be(HttpStatusCode.Created);

        var body = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);

        body.GetProperty("name").GetString().Should().Be("Blue T-Shirt");
        body.GetProperty("color").GetString().Should().Be("blue");
    }

    [Fact]
    public async Task Create_WithoutAuthToken_ReturnsUnauthorized()
    {
        var request = new
        {
            name = "X",
            imageUrl = "https://x.com/x.jpg",
            category = "top",
            color = "red"
        };

        var response = await _client.PostAsJsonAsync(
            "/api/clothingitem", request);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task GetAll_OnlyReturnsCurrentUsersItems()
    {
        var tokenA = await AuthenticateAsync();

        await _client.PostAsJsonAsync("/api/clothingitem", new
        {
            name = "User A's Jacket",
            imageUrl = AuthTestHelper.CreateCloudinaryImageUrl(tokenA),
            category = "outerwear",
            color = "black"
        });

        var (tokenB, _) = await AuthTestHelper.RegisterAndLoginAsync(
            _client, _factory);

        AuthTestHelper.UseToken(_client, tokenB);

        var response = await _client.GetAsync("/api/clothingitem");

        var items = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);

        items.GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task GetAll_FilteredByCategory_ReturnsOnlyMatchingItems()
    {
        var token = await AuthenticateAsync();

        await _client.PostAsJsonAsync("/api/clothingitem", new
        {
            name = "Jeans",
            imageUrl = AuthTestHelper.CreateCloudinaryImageUrl(token),
            category = "bottom",
            color = "blue"
        });

        await _client.PostAsJsonAsync("/api/clothingitem", new
        {
            name = "Sneakers",
            imageUrl = AuthTestHelper.CreateCloudinaryImageUrl(token),
            category = "footwear",
            color = "white"
        });

        var response = await _client.GetAsync(
            "/api/clothingitem?category=bottom");

        var items = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);

        items.GetArrayLength().Should().Be(1);
        items[0].GetProperty("category").GetString().Should().Be("bottom");
    }

    [Fact]
    public async Task Delete_OwnItem_ReturnsNoContentAndRemovesIt()
    {
        var token = await AuthenticateAsync();

        var createResponse = await _client.PostAsJsonAsync(
            "/api/clothingitem", new
            {
                name = "To Delete",
                imageUrl = AuthTestHelper.CreateCloudinaryImageUrl(token),
                category = "top",
                color = "green"
            });

        createResponse.StatusCode.Should().Be(HttpStatusCode.Created);

        var created = await createResponse.Content
            .ReadFromJsonAsync<JsonElement>(JsonOptions);

        var id = created.GetProperty("id").GetString();

        var deleteResponse = await _client.DeleteAsync(
            $"/api/clothingitem/{id}");

        var getResponse = await _client.GetAsync(
            $"/api/clothingitem/{id}");

        deleteResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);
        getResponse.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Delete_AnotherUsersItem_ReturnsNotFound()
    {
        var tokenA = await AuthenticateAsync();

        var createResponse = await _client.PostAsJsonAsync(
            "/api/clothingitem", new
            {
                name = "User A's Item",
                imageUrl = AuthTestHelper.CreateCloudinaryImageUrl(tokenA),
                category = "top",
                color = "red"
            });

        createResponse.StatusCode.Should().Be(HttpStatusCode.Created);

        var created = await createResponse.Content
            .ReadFromJsonAsync<JsonElement>(JsonOptions);

        var id = created.GetProperty("id").GetString();

        var (tokenB, _) = await AuthTestHelper.RegisterAndLoginAsync(
            _client, _factory);

        AuthTestHelper.UseToken(_client, tokenB);

        var deleteResponse = await _client.DeleteAsync(
            $"/api/clothingitem/{id}");

        deleteResponse.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task GetById_NonExistentId_ReturnsNotFound()
    {
        await AuthenticateAsync();

        var response = await _client.GetAsync(
            "/api/clothingitem/000000000000000000000000");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
}
