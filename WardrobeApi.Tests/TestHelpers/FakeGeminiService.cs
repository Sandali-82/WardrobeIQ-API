using WardrobeApi.Models;
using WardrobeApi.Services;

namespace WardrobeApi.Tests.TestHelpers;

// Test double for IGeminiService - tests must never hit the real Gemini
// API (slow, costs quota, non-deterministic, needs network/API key).
// Returns fixed, predictable values so controller tests can focus on the
// controller's own logic (validation, DB updates, response shaping)
// rather than on what a real AI model happens to say.
public class FakeGeminiService : IGeminiService
{
    public string UndertoneToReturn { get; set; } = "warm";
    public string UndertoneExplanationToReturn { get; set; } = "Warm golden tones observed.";
    public bool ThrowOnNextCall { get; set; } = false;

    public Exception? ExceptionToThrowOnNextCall { get; set; }

    // When set, SuggestOutfitAsync returns exactly these ids instead of the
    // default "first two items in the wardrobe" - lets tests simulate the
    // AI "hallucinating" an id that isn't actually in the user's wardrobe,
    // to verify the controller filters it out.
    public List<string>? SuggestedItemIdsOverride { get; set; } = null;
    public string SuggestionExplanationToReturn { get; set; } = "Fake suggestion explanation.";

    public Task<(List<string> ItemIds, string Explanation)> SuggestOutfitAsync(
        List<ClothingItem> wardrobe, string occasion, string? notes,
        string? faceShape = null, string? bodyShape = null, string? skinUndertone = null)
    {
        ThrowIfConfigured();

        var ids = SuggestedItemIdsOverride ?? wardrobe.Take(2).Select(i => i.Id).ToList();
        return Task.FromResult((ids, SuggestionExplanationToReturn));
    }

    public Task<(string Undertone, string Explanation)> AnalyzeSkinUndertoneAsync(
        string imageBase64, string mimeType)
    {
        ThrowIfConfigured();

        return Task.FromResult((UndertoneToReturn, UndertoneExplanationToReturn));
    }

    public Task<(string Necklines, string Hairstyles, string Sleeves, string Silhouettes, string Colors, string Avoid)>
        GetStylingGuideAsync(string? faceShape, string? bodyShape, string? skinUndertone)
    {
        ThrowIfConfigured();

        return Task.FromResult((
            Necklines: "V-necks",
            Hairstyles: "Layered cuts",
            Sleeves: "Cap sleeves",
            Silhouettes: "A-line",
            Colors: "Warm earth tones",
            Avoid: "Boxy cuts"
        ));
    }

    private void ThrowIfConfigured()
    {
        if (ExceptionToThrowOnNextCall is { } exception)
        {
            ExceptionToThrowOnNextCall = null;
            throw exception;
        }

        if (ThrowOnNextCall)
            throw new InvalidOperationException("Simulated Gemini failure.");
    }
}