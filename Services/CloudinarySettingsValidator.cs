using Microsoft.Extensions.Options;
using WardrobeApi.Models;

namespace WardrobeApi.Services;

public sealed class CloudinarySettingsValidator
    : IValidateOptions<CloudinarySettings>
{
    public ValidateOptionsResult Validate(
        string? name,
        CloudinarySettings settings)
    {
        var failures = new List<string>();

        if (string.IsNullOrWhiteSpace(settings.CloudName))
            failures.Add("Cloudinary:CloudName is required.");

        if (string.IsNullOrWhiteSpace(settings.ApiKey))
            failures.Add("Cloudinary:ApiKey is required.");

        if (string.IsNullOrWhiteSpace(settings.ApiSecret))
            failures.Add("Cloudinary:ApiSecret is required.");

        return failures.Count > 0
            ? ValidateOptionsResult.Fail(failures)
            : ValidateOptionsResult.Success;
    }
}
