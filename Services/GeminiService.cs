using System.Text;
using System.Text.Json;
using WardrobeApi.Models;

namespace WardrobeApi.Services;

// Talks to Google's Gemini API for:
// 1) reasoning over a wardrobe to suggest an outfit for an occasion
// 2) analyzing a photo to estimate skin undertone (warm/cool/neutral)
// 3) a one-time general styling guide (necklines/hair/sleeves/colors)
public class GeminiService : IGeminiService
{
    private readonly HttpClient _http;
    private readonly IConfiguration _config;
    private readonly ILogger<GeminiService> _logger;

    // Tried in order for every request. If a model is unavailable/overloaded
    // (404/503/429), we fall back to the next one instead of failing outright.
    private static readonly string[] ModelFallbackChain =
    {
        "gemini-3.8-flash",
        "gemini-3.5-flash",
        "gemini-3.5-flash-lite",
        "gemini-3.1-flash-lite"
    };

    public GeminiService(HttpClient http, IConfiguration config, ILogger<GeminiService> logger)
    {
        _http = http;
        _config = config;
        _logger = logger;
    }

    public async Task<(List<string> ItemIds, string Explanation)> SuggestOutfitAsync(
        List<ClothingItem> wardrobe, string occasion, string? notes,
        string? faceShape = null, string? bodyShape = null, string? skinUndertone = null)
    {
        var apiKey = RequireApiKey();

        var wardrobeForPrompt = wardrobe.Select(i => new
        {
            id = i.Id,
            name = i.Name,
            category = i.Category,
            color = i.Color,
            season = i.Season
        });

        var prompt = $$"""
            You are a fashion assistant. A user has the following wardrobe items (JSON array):
            {{JsonSerializer.Serialize(wardrobeForPrompt)}}

            Occasion: {{occasion}}
            Extra notes from the user: {{(string.IsNullOrWhiteSpace(notes) ? "none" : notes)}}
            User's face shape: {{(string.IsNullOrWhiteSpace(faceShape) ? "unknown - ignore this factor" : faceShape)}}
            User's body shape: {{(string.IsNullOrWhiteSpace(bodyShape) ? "unknown - ignore this factor" : bodyShape)}}
            User's skin undertone: {{(string.IsNullOrWhiteSpace(skinUndertone) ? "unknown - ignore this factor" : skinUndertone)}}

            Pick the items (by "id") from the wardrobe above that best form ONE complete outfit
            for this occasion. If face shape, body shape, and/or skin undertone are known, factor
            in established styling guidance (necklines for face shape, silhouettes for body shape,
            color choices for undertone) and briefly mention that reasoning in the explanation.
            Only use ids that appear in the list above - never invent ids.
            Respond with ONLY valid JSON in this exact shape, no markdown fences:
            {"itemIds": ["<id1>", "<id2>"], "explanation": "<one short paragraph explaining the choice>"}
            """;

        var requestBody = new
        {
            contents = new[] { new { parts = new[] { new { text = prompt } } } },
            generationConfig = new { response_mime_type = "application/json" }
        };

        var raw = await SendGeminiRequestAsync(apiKey, requestBody);
        var text = ExtractTextFromResponse(raw);

        using var parsed = JsonDocument.Parse(text);
        var itemIds = parsed.RootElement.GetProperty("itemIds")
            .EnumerateArray().Select(e => e.GetString()!).ToList();
        var explanation = parsed.RootElement.GetProperty("explanation").GetString() ?? "";

        return (itemIds, explanation);
    }

    public async Task<(string Undertone, string Explanation)> AnalyzeSkinUndertoneAsync(
        string imageBase64, string mimeType)
    {
        var apiKey = RequireApiKey();
        _logger.LogInformation("Undertone analysis requested, image base64 length {Length}, mime type {MimeType}",
         imageBase64.Length, mimeType);

        var prompt = """
            Look at the skin visible in this photo (face, neck, or inner wrist) and estimate
            the person's skin undertone as one of: "warm", "cool", or "neutral".
            Respond with ONLY valid JSON in this exact shape, no markdown fences:
            {"undertone": "warm|cool|neutral", "explanation": "<one short sentence on what you observed>"}
            """;

        var requestBody = new
        {
            contents = new[]
            {
                new
                {
                    parts = new object[]
                    {
                        new { text = prompt },
                        new { inline_data = new { mime_type = mimeType, data = imageBase64 } }
                    }
                }
            },
            generationConfig = new { response_mime_type = "application/json" }
        };

        var raw = await SendGeminiRequestAsync(apiKey, requestBody);
        var text = ExtractTextFromResponse(raw);

        using var parsed = JsonDocument.Parse(text);
        var undertone = parsed.RootElement.GetProperty("undertone").GetString() ?? "neutral";
        var explanation = parsed.RootElement.GetProperty("explanation").GetString() ?? "";

        return (undertone, explanation);
    }

    public async Task<(string Necklines, string Hairstyles, string Sleeves, string Silhouettes, string Colors, string Avoid)>
        GetStylingGuideAsync(string? faceShape, string? bodyShape, string? skinUndertone)
    {
        var apiKey = RequireApiKey();

        var prompt = $$"""
            You are a fashion/styling assistant. Build a general styling reference guide for
            a user with these attributes:
            Face shape: {{(string.IsNullOrWhiteSpace(faceShape) ? "unknown - skip this factor" : faceShape)}}
            Body shape: {{(string.IsNullOrWhiteSpace(bodyShape) ? "unknown - skip this factor" : bodyShape)}}
            Skin undertone: {{(string.IsNullOrWhiteSpace(skinUndertone) ? "unknown - skip this factor" : skinUndertone)}}

            Give concise, practical guidance (1-2 sentences each) covering:
            - necklines/collars that suit the face shape
            - hairstyles that suit the face shape
            - sleeve styles that suit the body shape
            - overall silhouettes/cuts that suit the body shape
            - colors that suit the skin undertone
            - a short list of things to avoid across all three factors

            Respond with ONLY valid JSON in this exact shape, no markdown fences:
            {"necklines": "...", "hairstyles": "...", "sleeves": "...", "silhouettes": "...", "colors": "...", "avoid": "..."}
            """;

        var requestBody = new
        {
            contents = new[] { new { parts = new[] { new { text = prompt } } } },
            generationConfig = new { response_mime_type = "application/json" }
        };

        var raw = await SendGeminiRequestAsync(apiKey, requestBody);
        var text = ExtractTextFromResponse(raw);

        using var parsed = JsonDocument.Parse(text);
        string Get(string field) => parsed.RootElement.GetProperty(field).GetString() ?? "";

        return (Get("necklines"), Get("hairstyles"), Get("sleeves"), Get("silhouettes"), Get("colors"), Get("avoid"));
    }

    private string RequireApiKey()
    {
        var apiKey = _config["Gemini:ApiKey"];
        if (string.IsNullOrWhiteSpace(apiKey))
            throw new InvalidOperationException("Gemini:ApiKey is not configured in appsettings.json / user secrets.");
        return apiKey;
    }

    // Per-model time limit. A model that is slow to answer is abandoned so the
    // next one in the chain gets a chance, instead of making the user wait.
    public TimeSpan PerModelTimeout { get; init; } = TimeSpan.FromSeconds(40);

    // Tries each model in ModelFallbackChain in order and returns the first
    // successful response. Any failure (503 overloaded, 429 quota, 404 missing
    // model, timeout, network error) moves straight to the next model, because
    // retrying the same model usually hits the same problem.
    private async Task<string> SendGeminiRequestAsync(string apiKey, object requestBody)
    {
        var jsonBody = JsonSerializer.Serialize(requestBody);
        _logger.LogInformation("Sending Gemini request, payload size {Bytes} bytes", jsonBody.Length);

        var errors = new List<string>();

        foreach (var model in ModelFallbackChain)
        {
            // The API key goes in a header instead of the query string so it never
            // shows up in request URL logs.
            var url = $"https://generativelanguage.googleapis.com/v1beta/models/{model}:generateContent";

            using var cts = new CancellationTokenSource(PerModelTimeout);

            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, url)
                {
                    Content = new StringContent(jsonBody, Encoding.UTF8, "application/json")
                };
                request.Headers.Add("x-goog-api-key", apiKey);

                using var response = await _http.SendAsync(request, cts.Token);
                var raw = await response.Content.ReadAsStringAsync(cts.Token);

                if (response.IsSuccessStatusCode)
                {
                    _logger.LogInformation("Gemini model {Model} succeeded", model);
                    return raw;
                }

                var shortBody = raw.Length > 500 ? raw[..500] : raw;
                _logger.LogWarning("Gemini model {Model} returned {Status}: {Body}",
                    model, (int)response.StatusCode, shortBody);
                errors.Add($"{model} ({(int)response.StatusCode}): {shortBody}");
            }
            catch (OperationCanceledException)
            {
                _logger.LogWarning("Gemini model {Model} timed out after {Seconds}s",
                    model, PerModelTimeout.TotalSeconds);
                errors.Add($"{model} (timeout after {PerModelTimeout.TotalSeconds}s)");
            }
            catch (HttpRequestException ex)
            {
                _logger.LogWarning(ex, "Gemini model {Model} request failed (network error)", model);
                errors.Add($"{model} (network error): {ex.Message}");
            }
        }

        _logger.LogError("All Gemini models failed");
        throw new InvalidOperationException(
            $"All Gemini models failed. Details: {string.Join(" | ", errors)}");
    }
    private string ExtractTextFromResponse(string raw)
    {
        try
        {
            using var doc = JsonDocument.Parse(raw);

            if (!doc.RootElement.TryGetProperty("candidates", out var candidates)
                || candidates.ValueKind != JsonValueKind.Array
                || candidates.GetArrayLength() == 0)
            {
                throw new InvalidOperationException("Gemini returned no candidates.");
            }

            var parts = candidates[0].GetProperty("content").GetProperty("parts");
            if (parts.GetArrayLength() == 0)
                throw new InvalidOperationException("Gemini returned no content parts.");

            return parts[0].GetProperty("text").GetString() ?? "{}";
        }
        catch (Exception ex) when (ex is KeyNotFoundException or InvalidOperationException
                                       or ArgumentOutOfRangeException or IndexOutOfRangeException
                                       or JsonException)
        {
            var shortRaw = raw.Length > 500 ? raw[..500] : raw;
            _logger.LogError(ex, "Unexpected Gemini response shape: {Raw}", shortRaw);
            throw new InvalidOperationException("Gemini returned an unexpected response.", ex);
        }
    }
}