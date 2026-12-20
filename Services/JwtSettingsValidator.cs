using System.Text;
using Microsoft.Extensions.Options;
using WardrobeApi.Models;

namespace WardrobeApi.Services;

public sealed class JwtSettingsValidator : IValidateOptions<JwtSettings>
{
    public ValidateOptionsResult Validate(
        string? name,
        JwtSettings settings)
    {
        var failures = new List<string>();

        if (string.IsNullOrWhiteSpace(settings.Key))
        {
            failures.Add("Jwt:Key is required.");
        }
        else if (Encoding.UTF8.GetByteCount(settings.Key) < 32)
        {
            failures.Add(
                "Jwt:Key must be at least 32 bytes for HS256.");
        }

        if (string.IsNullOrWhiteSpace(settings.Issuer))
        {
            failures.Add("Jwt:Issuer is required.");
        }

        if (string.IsNullOrWhiteSpace(settings.Audience))
        {
            failures.Add("Jwt:Audience is required.");
        }

        return failures.Count > 0
            ? ValidateOptionsResult.Fail(failures)
            : ValidateOptionsResult.Success;
    }
}
