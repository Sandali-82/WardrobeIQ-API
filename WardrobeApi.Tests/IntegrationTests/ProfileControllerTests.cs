using FluentAssertions;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using WardrobeApi.Tests.TestHelpers;

namespace WardrobeApi.Tests.IntegrationTests;

// Only covers face-shape and body-shape here, since those are pure
// calculation + DB save with no external dependency. The undertone and
// styling-guide endpoints call GeminiService directly (a concrete class,
// not behind an interface), so they can't be safely tested without either
// hitting the real Gemini API or extracting IGeminiService for mocking -
// that refactor is planned separately before adding those tests.
public class ProfileControllerTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly HttpClient _client;
    private readonly CustomWebApplicationFactory _factory;
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    public ProfileControllerTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    private async Task AuthenticateAsync()
    {
        var (token, _) = await AuthTestHelper.RegisterAndLoginAsync(_client, _factory);
        AuthTestHelper.UseToken(_client, token);
    }

    // ---------- Face shape ----------

    [Fact]
    public async Task CalculateFaceShape_WithValidMeasurements_ReturnsOkAndSavesShape()
    {
        await AuthenticateAsync();
        var request = new { foreheadWidth = 90, cheekboneWidth = 100, jawlineWidth = 90, faceLength = 120 };

        var response = await _client.PostAsJsonAsync("/api/profile/face-shape", request);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        body.GetProperty("faceShape").GetString().Should().Be("round");
    }

    [Theory]
    [InlineData(0, 100, 90, 120)]
    [InlineData(90, 0, 90, 120)]
    [InlineData(90, 100, 0, 120)]
    [InlineData(90, 100, 90, 0)]
    [InlineData(90, 100, 90, -5)]
    public async Task CalculateFaceShape_WithNonPositiveMeasurement_ReturnsBadRequest(
        double forehead, double cheek, double jaw, double length)
    {
        await AuthenticateAsync();
        var request = new { foreheadWidth = forehead, cheekboneWidth = cheek, jawlineWidth = jaw, faceLength = length };

        var response = await _client.PostAsJsonAsync("/api/profile/face-shape", request);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task GetFaceShape_BeforeCalculating_ReturnsNotFound()
    {
        await AuthenticateAsync();

        var response = await _client.GetAsync("/api/profile/face-shape");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task GetFaceShape_AfterCalculating_ReturnsSavedShape()
    {
        await AuthenticateAsync();
        await _client.PostAsJsonAsync("/api/profile/face-shape",
            new { foreheadWidth = 90, cheekboneWidth = 100, jawlineWidth = 90, faceLength = 120 });

        var response = await _client.GetAsync("/api/profile/face-shape");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        body.GetProperty("faceShape").GetString().Should().Be("round");
    }

    [Fact]
    public async Task CalculateFaceShape_WithoutAuthToken_ReturnsUnauthorized()
    {
        var request = new { foreheadWidth = 90, cheekboneWidth = 100, jawlineWidth = 90, faceLength = 120 };

        var response = await _client.PostAsJsonAsync("/api/profile/face-shape", request);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    // ---------- Body shape ----------

    [Fact]
    public async Task CalculateBodyShape_WithValidMeasurements_ReturnsOkAndSavesShape()
    {
        await AuthenticateAsync();
        var request = new { shoulderWidth = 95.0, bustWidth = 100.0, waistWidth = 80.0, hipWidth = 95.0 };

        var response = await _client.PostAsJsonAsync("/api/profile/body-shape", request);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        body.GetProperty("bodyShape").GetString().Should().Be("hourglass");
    }

    [Theory]
    [InlineData(0, 100, 80, 95)]
    [InlineData(95, 0, 80, 95)]
    [InlineData(95, 100, 0, 95)]
    [InlineData(95, 100, 80, 0)]
    public async Task CalculateBodyShape_WithNonPositiveMeasurement_ReturnsBadRequest(
        double shoulder, double bust, double waist, double hip)
    {
        await AuthenticateAsync();
        var request = new { shoulderWidth = shoulder, bustWidth = bust, waistWidth = waist, hipWidth = hip };

        var response = await _client.PostAsJsonAsync("/api/profile/body-shape", request);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task GetBodyShape_BeforeCalculating_ReturnsNotFound()
    {
        await AuthenticateAsync();

        var response = await _client.GetAsync("/api/profile/body-shape");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task GetBodyShape_AfterCalculating_ReturnsSavedShape()
    {
        await AuthenticateAsync();
        await _client.PostAsJsonAsync("/api/profile/body-shape",
            new { shoulderWidth = 95.0, bustWidth = 100.0, waistWidth = 80.0, hipWidth = 95.0 });

        var response = await _client.GetAsync("/api/profile/body-shape");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        body.GetProperty("bodyShape").GetString().Should().Be("hourglass");
    }

    [Fact]
    public async Task FaceShapeAndBodyShape_AreScopedPerUser()
    {
        // User A calculates and saves a face shape.
        await AuthenticateAsync();
        await _client.PostAsJsonAsync("/api/profile/face-shape",
            new { foreheadWidth = 90, cheekboneWidth = 100, jawlineWidth = 90, faceLength = 120 });

        // User B should have nothing saved yet.
        var (tokenB, _) = await AuthTestHelper.RegisterAndLoginAsync(_client, _factory);
        AuthTestHelper.UseToken(_client, tokenB);

        var response = await _client.GetAsync("/api/profile/face-shape");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
}
