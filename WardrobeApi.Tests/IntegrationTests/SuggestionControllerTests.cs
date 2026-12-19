using FluentAssertions;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using WardrobeApi.Tests.TestHelpers;

namespace WardrobeApi.Tests.IntegrationTests;

public class SuggestionControllerTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly HttpClient _client;
    private readonly CustomWebApplicationFactory _factory;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public SuggestionControllerTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();

        _factory.FakeGeminiService.ThrowOnNextCall = false;
        _factory.FakeGeminiService.SuggestedItemIdsOverride = null;
        _factory.FakeGeminiService.SuggestionExplanationToReturn =
            "Fake suggestion explanation.";
    }

    private async Task<string> AuthenticateAsync()
    {
        var (token, _) = await AuthTestHelper.RegisterAndLoginAsync(
            _client, _factory);

        AuthTestHelper.UseToken(_client, token);
        return token;
    }

    private async Task<string> CreateClothingItemAsync(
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

    private async Task<string> GetAnAllowedOccasionAsync()
    {
        var response = await _client.GetAsync(
            "/api/suggestion/occasion-types");

        var occasions = await response.Content
            .ReadFromJsonAsync<string[]>(JsonOptions);

        return occasions!.First();
    }

    [Fact]
    public async Task GetOccasionTypes_WithoutAuth_ReturnsOkWithNonEmptyList()
    {
        var response = await _client.GetAsync(
            "/api/suggestion/occasion-types");

        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var occasions = await response.Content
            .ReadFromJsonAsync<string[]>(JsonOptions);

        occasions.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task SuggestForOccasion_WithInvalidOccasion_ReturnsBadRequest()
    {
        var token = await AuthenticateAsync();
        await CreateClothingItemAsync(token);

        var response = await _client.PostAsJsonAsync(
            "/api/suggestion/occasion",
            new { occasion = "not-a-real-occasion-xyz" });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task SuggestForOccasion_WithEmptyWardrobe_ReturnsBadRequest()
    {
        await AuthenticateAsync();

        var occasion = await GetAnAllowedOccasionAsync();

        var response = await _client.PostAsJsonAsync(
            "/api/suggestion/occasion",
            new { occasion });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task SuggestForOccasion_WithValidRequest_ReturnsOkWithSuggestion()
    {
        var token = await AuthenticateAsync();
        await CreateClothingItemAsync(token);

        var occasion = await GetAnAllowedOccasionAsync();

        _factory.FakeGeminiService.SuggestionExplanationToReturn =
            "Great pick for the occasion.";

        var response = await _client.PostAsJsonAsync(
            "/api/suggestion/occasion",
            new { occasion });

        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var body = await response.Content
            .ReadFromJsonAsync<JsonElement>(JsonOptions);

        body.GetProperty("explanation").GetString()
            .Should().Be("Great pick for the occasion.");
    }

    [Fact]
    public async Task SuggestForOccasion_WhenGeminiReturnsIdNotInWardrobe_FiltersItOut()
    {
        var token = await AuthenticateAsync();
        var realItemId = await CreateClothingItemAsync(token);

        var occasion = await GetAnAllowedOccasionAsync();

        _factory.FakeGeminiService.SuggestedItemIdsOverride =
            new List<string>
            {
                realItemId,
                "000000000000000000000000"
            };

        var response = await _client.PostAsJsonAsync(
            "/api/suggestion/occasion",
            new { occasion });

        var body = await response.Content
            .ReadFromJsonAsync<JsonElement>(JsonOptions);

        var returnedIds = body.GetProperty("suggestedItemIds")
            .EnumerateArray()
            .Select(e => e.GetString())
            .ToList();

        returnedIds.Should().ContainSingle().Which.Should().Be(realItemId);
    }

    [Fact]
    public async Task SuggestForOccasion_WhenGeminiFails_ReturnsBadGateway()
    {
        var token = await AuthenticateAsync();
        await CreateClothingItemAsync(token);

        var occasion = await GetAnAllowedOccasionAsync();

        _factory.FakeGeminiService.ThrowOnNextCall = true;

        var response = await _client.PostAsJsonAsync(
            "/api/suggestion/occasion",
            new { occasion });

        response.StatusCode.Should().Be(HttpStatusCode.BadGateway);
    }

    [Fact]
    public async Task SuggestForOccasion_WithoutAuthToken_ReturnsUnauthorized()
    {
        var response = await _client.PostAsJsonAsync(
            "/api/suggestion/occasion",
            new { occasion = "casual" });

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
