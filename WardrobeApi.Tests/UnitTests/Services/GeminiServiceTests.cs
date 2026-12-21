using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using System.Net;
using System.Text.Json;
using WardrobeApi.Models;
using WardrobeApi.Services;
using WardrobeApi.Tests.TestHelpers;

namespace WardrobeApi.Tests.UnitTests.Services;

// The HTTP layer is replaced with FakeHttpMessageHandler, so these tests run
// the real model fallback, timeout, and response parsing code without calling
// the real Gemini API.
public class GeminiServiceTests
{
    private const string ApiKey = "test-api-key-123";

    // A made-up base64 payload with no characters that JSON encoders escape.
    private const string ImageBase64 = "QUJDREVG";

    private const string UndertoneJson = """{"undertone":"warm","explanation":"Golden tones"}""";

    // Wraps text the way Gemini does: candidates[0].content.parts[0].text
    private static string GeminiResponse(string text) =>
        JsonSerializer.Serialize(new
        {
            candidates = new[] { new { content = new { parts = new[] { new { text } } } } }
        });

    private static GeminiService CreateService(
        FakeHttpMessageHandler handler, string? apiKey = ApiKey, TimeSpan? timeout = null)
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Gemini:ApiKey"] = apiKey })
            .Build();

        return new GeminiService(new HttpClient(handler), config, NullLogger<GeminiService>.Instance)
        {
            PerModelTimeout = timeout ?? TimeSpan.FromSeconds(5)
        };
    }

    private static List<ClothingItem> Wardrobe() => new()
    {
        new ClothingItem { Id = "a1", Name = "Blue shirt", Category = "top", Color = "blue", Season = "summer" }
    };

    // ---------- Model fallback ----------

    [Fact]
    public async Task WhenTheFirstModelSucceeds_OnlyOneRequestIsSent()
    {
        var handler = new FakeHttpMessageHandler().Respond(HttpStatusCode.OK, GeminiResponse(UndertoneJson));
        var service = CreateService(handler);

        var result = await service.AnalyzeSkinUndertoneAsync(ImageBase64, "image/jpeg");

        result.Undertone.Should().Be("warm");
        handler.RequestUrls.Should().HaveCount(1);
    }

    [Theory]
    [InlineData(503)] // overloaded
    [InlineData(429)] // quota exceeded
    [InlineData(404)] // model not available
    [InlineData(500)] // any other server error
    public async Task WhenAModelFails_TheNextModelIsTriedImmediately(int status)
    {
        var handler = new FakeHttpMessageHandler()
            .Respond((HttpStatusCode)status, """{"error":{"message":"failed"}}""")
            .Respond(HttpStatusCode.OK, GeminiResponse(UndertoneJson));
        var service = CreateService(handler);

        var result = await service.AnalyzeSkinUndertoneAsync(ImageBase64, "image/jpeg");

        result.Undertone.Should().Be("warm");
        handler.RequestUrls.Should().HaveCount(2, "a failing model is not retried");
        handler.RequestUrls[1].Should().NotBe(handler.RequestUrls[0], "the next model in the chain is used");
    }

    [Fact]
    public async Task WhenEveryModelFails_ThrowsGenericErrorAndTriesEachModelOnce()
    {
        var handler = new FakeHttpMessageHandler()
            .RespondAlways(
                HttpStatusCode.ServiceUnavailable,
                """{"error":"busy"}""");

        var service = CreateService(handler);

        Func<Task> act = () =>
            service.AnalyzeSkinUndertoneAsync(ImageBase64, "image/jpeg");

        var exception = await act.Should()
            .ThrowAsync<InvalidOperationException>();

        exception.Which.Message.Should().Be(
            "Gemini service is temporarily unavailable. Please try again later.");

        exception.Which.Message.Should().NotContain("busy");
        exception.Which.Message.Should().NotContain("503");

        handler.RequestUrls.Should().HaveCountGreaterThan(1);
        handler.RequestUrls.Should().OnlyHaveUniqueItems(
            "each model is tried only once");
    }

    [Fact]
    public async Task WhenAModelIsTooSlow_ItIsAbandonedAndTheNextModelIsUsed()
    {
        var handler = new FakeHttpMessageHandler()
            .Hang()
            .Respond(HttpStatusCode.OK, GeminiResponse(UndertoneJson));
        var service = CreateService(handler, timeout: TimeSpan.FromMilliseconds(100));

        var result = await service.AnalyzeSkinUndertoneAsync(ImageBase64, "image/jpeg");

        result.Undertone.Should().Be("warm");
        handler.RequestUrls.Should().HaveCount(2);
    }

    [Fact]
    public async Task WhenAModelHasANetworkError_TheNextModelIsUsed()
    {
        var handler = new FakeHttpMessageHandler()
            .Throw(new HttpRequestException("connection reset"))
            .Respond(HttpStatusCode.OK, GeminiResponse(UndertoneJson));
        var service = CreateService(handler);

        var result = await service.AnalyzeSkinUndertoneAsync(ImageBase64, "image/jpeg");

        result.Undertone.Should().Be("warm");
        handler.RequestUrls.Should().HaveCount(2);
    }

    // ---------- API key ----------

    [Fact]
    public async Task TheApiKeyIsSentInAHeaderAndNeverInTheUrl()
    {
        var handler = new FakeHttpMessageHandler().Respond(HttpStatusCode.OK, GeminiResponse(UndertoneJson));
        var service = CreateService(handler);

        await service.AnalyzeSkinUndertoneAsync(ImageBase64, "image/jpeg");

        handler.ApiKeyHeaders[0].Should().Be(ApiKey);
        handler.RequestUrls[0].Should().NotContain(ApiKey);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task WithoutAnApiKey_ThrowsBeforeAnyRequestIsSent(string? apiKey)
    {
        var handler = new FakeHttpMessageHandler();
        var service = CreateService(handler, apiKey);

        Func<Task> act = () => service.AnalyzeSkinUndertoneAsync(ImageBase64, "image/jpeg");

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("*Gemini:ApiKey*");
        handler.RequestUrls.Should().BeEmpty();
    }

    // ---------- Unexpected responses ----------

    [Theory]
    [InlineData("{}")]
    [InlineData("not json at all")]
    [InlineData("""{"promptFeedback":{"blockReason":"SAFETY"}}""")]
    public async Task WhenGeminiAnswersWithAnUnexpectedShape_ThrowsAClearError(string rawBody)
    {
        var handler = new FakeHttpMessageHandler().Respond(HttpStatusCode.OK, rawBody);
        var service = CreateService(handler);

        Func<Task> act = () => service.AnalyzeSkinUndertoneAsync(ImageBase64, "image/jpeg");

        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("*unexpected response*");
    }

    // If this fails with IndexOutOfRangeException, add IndexOutOfRangeException
    // to the catch filter in ExtractTextFromResponse - that is a real gap.
    [Fact]
    public async Task WhenGeminiReturnsAnEmptyCandidateList_ThrowsAClearError()
    {
        var handler = new FakeHttpMessageHandler().Respond(HttpStatusCode.OK, """{"candidates":[]}""");
        var service = CreateService(handler);

        Func<Task> act = () => service.AnalyzeSkinUndertoneAsync(ImageBase64, "image/jpeg");

        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("*unexpected response*");
    }

    // ---------- SuggestOutfitAsync ----------

    [Fact]
    public async Task SuggestOutfit_ReturnsTheItemIdsAndExplanationFromGemini()
    {
        var handler = new FakeHttpMessageHandler().Respond(HttpStatusCode.OK,
            GeminiResponse("""{"itemIds":["a1","b2"],"explanation":"Great match"}"""));
        var service = CreateService(handler);

        var (itemIds, explanation) = await service.SuggestOutfitAsync(Wardrobe(), "wedding", null);

        itemIds.Should().Equal("a1", "b2");
        explanation.Should().Be("Great match");
    }

    [Fact]
    public async Task SuggestOutfit_SendsTheWardrobeOccasionNotesAndKnownProfileToGemini()
    {
        var handler = new FakeHttpMessageHandler().Respond(HttpStatusCode.OK,
            GeminiResponse("""{"itemIds":[],"explanation":"x"}"""));
        var service = CreateService(handler);

        await service.SuggestOutfitAsync(Wardrobe(), "wedding", "outdoor ceremony",
            faceShape: "round", bodyShape: "hourglass", skinUndertone: "cool");

        var body = handler.RequestBodies[0];
        body.Should().Contain("Blue shirt");
        body.Should().Contain("wedding");
        body.Should().Contain("outdoor ceremony");
        body.Should().Contain("round");
        body.Should().Contain("hourglass");
        body.Should().Contain("cool");
    }

    [Fact]
    public async Task SuggestOutfit_TellsGeminiToIgnoreUnknownProfileFactors()
    {
        var handler = new FakeHttpMessageHandler().Respond(HttpStatusCode.OK,
            GeminiResponse("""{"itemIds":[],"explanation":"x"}"""));
        var service = CreateService(handler);

        await service.SuggestOutfitAsync(Wardrobe(), "casual", null);

        handler.RequestBodies[0].Should().Contain("unknown - ignore this factor");
    }

    // ---------- AnalyzeSkinUndertoneAsync ----------

    [Fact]
    public async Task AnalyzeUndertone_SendsTheImageAndItsMimeType()
    {
        var handler = new FakeHttpMessageHandler().Respond(HttpStatusCode.OK, GeminiResponse(UndertoneJson));
        var service = CreateService(handler);

        await service.AnalyzeSkinUndertoneAsync(ImageBase64, "image/jpeg");

        handler.RequestBodies[0].Should().Contain(ImageBase64);
        handler.RequestBodies[0].Should().Contain("image/jpeg");
    }

    [Fact]
    public async Task AnalyzeUndertone_ReturnsTheUndertoneAndExplanation()
    {
        var handler = new FakeHttpMessageHandler().Respond(HttpStatusCode.OK, GeminiResponse(UndertoneJson));
        var service = CreateService(handler);

        var (undertone, explanation) = await service.AnalyzeSkinUndertoneAsync(ImageBase64, "image/jpeg");

        undertone.Should().Be("warm");
        explanation.Should().Be("Golden tones");
    }

    [Fact]
    public async Task AnalyzeUndertone_WhenGeminiReturnsANullUndertone_FallsBackToNeutral()
    {
        var handler = new FakeHttpMessageHandler().Respond(HttpStatusCode.OK,
            GeminiResponse("""{"undertone":null,"explanation":"Unclear"}"""));
        var service = CreateService(handler);

        var (undertone, _) = await service.AnalyzeSkinUndertoneAsync(ImageBase64, "image/jpeg");

        undertone.Should().Be("neutral");
    }

    // ---------- GetStylingGuideAsync ----------

    [Fact]
    public async Task StylingGuide_ReturnsAllSixSectionsFromGemini()
    {
        var handler = new FakeHttpMessageHandler().Respond(HttpStatusCode.OK, GeminiResponse(
            """{"necklines":"n","hairstyles":"h","sleeves":"s","silhouettes":"si","colors":"c","avoid":"a"}"""));
        var service = CreateService(handler);

        var guide = await service.GetStylingGuideAsync("round", "hourglass", "warm");

        guide.Necklines.Should().Be("n");
        guide.Hairstyles.Should().Be("h");
        guide.Sleeves.Should().Be("s");
        guide.Silhouettes.Should().Be("si");
        guide.Colors.Should().Be("c");
        guide.Avoid.Should().Be("a");
    }

    [Fact]
    public async Task StylingGuide_SendsTheKnownFaceBodyAndUndertoneToGemini()
    {
        var handler = new FakeHttpMessageHandler().Respond(HttpStatusCode.OK, GeminiResponse(
            """{"necklines":"","hairstyles":"","sleeves":"","silhouettes":"","colors":"","avoid":""}"""));
        var service = CreateService(handler);

        await service.GetStylingGuideAsync("oval", "pear", "neutral");

        var body = handler.RequestBodies[0];
        body.Should().Contain("oval");
        body.Should().Contain("pear");
        body.Should().Contain("neutral");
    }
}
