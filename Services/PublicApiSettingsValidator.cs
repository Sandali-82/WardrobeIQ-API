using Microsoft.Extensions.Options;
using WardrobeApi.Models;

namespace WardrobeApi.Services;

public sealed class PublicApiSettingsValidator
    : IValidateOptions<PublicApiSettings>
{
    public ValidateOptionsResult Validate(
        string? name,
        PublicApiSettings settings)
    {
        var failures = new List<string>();

        var baseUrl = settings.BaseUrl;

        if (string.IsNullOrWhiteSpace(baseUrl))
        {
            failures.Add("PublicApi:BaseUrl is required.");
        }
        else if (!string.Equals(
                     baseUrl,
                     baseUrl.Trim(),
                     StringComparison.Ordinal))
        {
            failures.Add(
                "PublicApi:BaseUrl must not contain leading or trailing whitespace.");
        }
        else if (!Uri.TryCreate(
                     baseUrl,
                     UriKind.Absolute,
                     out var uri) ||
                 !string.Equals(
                     uri.Scheme,
                     Uri.UriSchemeHttps,
                     StringComparison.OrdinalIgnoreCase) ||
                 string.IsNullOrWhiteSpace(uri.Host))
        {
            failures.Add(
                "PublicApi:BaseUrl must be a valid absolute HTTPS URL.");
        }
        else if (!string.IsNullOrEmpty(uri.UserInfo) ||
                 !string.IsNullOrEmpty(uri.Query) ||
                 !string.IsNullOrEmpty(uri.Fragment))
        {
            failures.Add(
                "PublicApi:BaseUrl must not contain credentials, query strings, or fragments.");
        }

        return failures.Count > 0
            ? ValidateOptionsResult.Fail(failures)
            : ValidateOptionsResult.Success;
    }
}

