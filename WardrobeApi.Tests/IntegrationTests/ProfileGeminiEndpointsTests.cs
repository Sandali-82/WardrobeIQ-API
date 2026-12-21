using FluentAssertions;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using WardrobeApi.Tests.TestHelpers;

namespace WardrobeApi.Tests.IntegrationTests;

public class ProfileGeminiEndpointsTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly HttpClient _client;
    private readonly CustomWebApplicationFactory _factory;
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    public ProfileGeminiEndpointsTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
        // Reset any per-test overrides on the shared fake before each test.
        _factory.FakeGeminiService.ThrowOnNextCall = false;
        _factory.FakeGeminiService.UndertoneToReturn = "warm";
        _factory.FakeGeminiService.UndertoneExplanationToReturn = "Warm golden tones observed.";
        _factory.FakeGeminiService.ExceptionToThrowOnNextCall = null;
    }

    private async Task AuthenticateAsync()
    {
        var (token, _) = await AuthTestHelper.RegisterAndLoginAsync(_client, _factory);
        AuthTestHelper.UseToken(_client, token);
    }

    // ---------- Undertone ----------

    [Fact]
    public async Task AnalyzeUndertone_WithImage_ReturnsOkAndSavesResult()
    {
        await AuthenticateAsync();
        _factory.FakeGeminiService.UndertoneToReturn = "cool";
        _factory.FakeGeminiService.UndertoneExplanationToReturn = "Cool pink undertones observed.";

        var response = await _client.PostAsJsonAsync("/api/profile/undertone",
            new { imageBase64 = "ZmFrZS1pbWFnZS1kYXRh", mimeType = "image/jpeg" });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        body.GetProperty("undertone").GetString().Should().Be("cool");
    }

    [Fact]
    public async Task AnalyzeUndertone_WithoutImage_ReturnsBadRequest()
    {
        await AuthenticateAsync();

        var response = await _client.PostAsJsonAsync("/api/profile/undertone",
            new { imageBase64 = "", mimeType = "image/jpeg" });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task AnalyzeUndertone_WhenGeminiFails_ReturnsBadGateway()
    {
        await AuthenticateAsync();
        _factory.FakeGeminiService.ThrowOnNextCall = true;

        var response = await _client.PostAsJsonAsync("/api/profile/undertone",
            new { imageBase64 = "ZmFrZS1pbWFnZS1kYXRh", mimeType = "image/jpeg" });

        response.StatusCode.Should().Be(HttpStatusCode.BadGateway);

        var body = await response.Content.ReadAsStringAsync();

        body.Should().Contain("Couldn't analyze the photo right now.");
        body.Should().NotContain("Simulated Gemini failure.");
    }

    [Fact]
    public async Task GetUndertone_AfterAnalyzing_ReturnsSavedValue()
    {
        await AuthenticateAsync();
        await _client.PostAsJsonAsync("/api/profile/undertone",
            new { imageBase64 = "ZmFrZS1pbWFnZS1kYXRh", mimeType = "image/jpeg" });

        var response = await _client.GetAsync("/api/profile/undertone");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        body.GetProperty("skinUndertone").GetString().Should().Be("warm");
    }

    [Fact]
    public async Task GetUndertone_BeforeAnalyzing_ReturnsNotFound()
    {
        await AuthenticateAsync();

        var response = await _client.GetAsync("/api/profile/undertone");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    // ---------- Styling guide ----------

    [Fact]
    public async Task GetStylingGuide_WithNoFactorsCalculatedYet_ReturnsBadRequest()
    {
        await AuthenticateAsync();

        var response = await _client.GetAsync("/api/profile/styling-guide");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task GetStylingGuide_AfterCalculatingFaceShape_ReturnsOkWithGuide()
    {
        await AuthenticateAsync();
        await _client.PostAsJsonAsync("/api/profile/face-shape",
            new { foreheadWidth = 90, cheekboneWidth = 100, jawlineWidth = 90, faceLength = 120 });

        var response = await _client.GetAsync("/api/profile/styling-guide");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        body.GetProperty("necklines").GetString().Should().Be("V-necks");
    }

    [Fact]
    public async Task GetStylingGuide_WhenGeminiFails_ReturnsBadGateway()
    {
        await AuthenticateAsync();
        await _client.PostAsJsonAsync("/api/profile/face-shape",
            new { foreheadWidth = 90, cheekboneWidth = 100, jawlineWidth = 90, faceLength = 120 });
        _factory.FakeGeminiService.ThrowOnNextCall = true;

        var response = await _client.GetAsync("/api/profile/styling-guide");

        response.StatusCode.Should().Be(HttpStatusCode.BadGateway);

        var body = await response.Content.ReadAsStringAsync();

        body.Should().Contain("Couldn't build a styling guide right now.");
        body.Should().NotContain("Simulated Gemini failure.");
    }

    [Fact]
    public async Task AnalyzeUndertone_WhenUnexpectedExceptionOccurs_ReturnsGenericInternalServerError()
    {
        await AuthenticateAsync();

        const string sensitiveDetail =
            "private-database-connection-detail";

        _factory.FakeGeminiService.ExceptionToThrowOnNextCall =
            new ArgumentException(sensitiveDetail);

        var response = await _client.PostAsJsonAsync(
            "/api/profile/undertone",
            new
            {
                imageBase64 = "ZmFrZS1pbWFnZS1kYXRh",
                mimeType = "image/jpeg"
            });

        response.StatusCode.Should()
            .Be(HttpStatusCode.InternalServerError);

        var body = await response.Content.ReadAsStringAsync();

        body.Should().Contain(
            "An unexpected error occurred. Please try again later.");

        body.Should().Contain("traceId");

        body.Should().NotContain(sensitiveDetail);
        body.Should().NotContain(nameof(ArgumentException));
    }
}
