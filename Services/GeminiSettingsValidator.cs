using Microsoft.Extensions.Options;
using WardrobeApi.Models;

namespace WardrobeApi.Services;

public sealed class GeminiSettingsValidator
    : IValidateOptions<GeminiSettings>
{
    public ValidateOptionsResult Validate(
        string? name,
        GeminiSettings settings)
    {
        if (string.IsNullOrWhiteSpace(settings.ApiKey))
        {
            return ValidateOptionsResult.Fail(
                "Gemini:ApiKey is required.");
        }

        if (settings.ApiKey.Contains(
                "your-", StringComparison.OrdinalIgnoreCase) ||
            (settings.ApiKey.Trim().StartsWith('<') &&
             settings.ApiKey.Trim().EndsWith('>')))
        {
            return ValidateOptionsResult.Fail(
                "Gemini:ApiKey must be replaced with a real API key.");
        }

        return ValidateOptionsResult.Success;
    }
}
