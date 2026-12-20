using System.Net.Mail;
using Microsoft.Extensions.Options;
using WardrobeApi.Models;

namespace WardrobeApi.Services;

public sealed class EmailSettingsValidator
    : IValidateOptions<EmailSettings>
{
    public ValidateOptionsResult Validate(
        string? name,
        EmailSettings settings)
    {
        var failures = new List<string>();

        if (string.IsNullOrWhiteSpace(settings.SenderEmail))
        {
            failures.Add("EmailSettings:SenderEmail is required.");
        }
        else if (!MailAddress.TryCreate(
                     settings.SenderEmail.Trim(),
                     out var address) ||
                 !string.Equals(
                     address.Address,
                     settings.SenderEmail.Trim(),
                     StringComparison.OrdinalIgnoreCase) ||
                 address.Address.StartsWith(
                     "your-", StringComparison.OrdinalIgnoreCase))
        {
            failures.Add(
                "EmailSettings:SenderEmail must be a valid email address.");
        }

        if (string.IsNullOrWhiteSpace(settings.BrevoApiKey))
        {
            failures.Add("EmailSettings:BrevoApiKey is required.");
        }
        else if (
            settings.BrevoApiKey.Trim().StartsWith(
                "your-", StringComparison.OrdinalIgnoreCase) ||
            (settings.BrevoApiKey.Trim().StartsWith('<') &&
             settings.BrevoApiKey.Trim().EndsWith('>')))
        {
            failures.Add(
                "EmailSettings:BrevoApiKey must be replaced with a real API key.");
        }

        return failures.Count > 0
            ? ValidateOptionsResult.Fail(failures)
            : ValidateOptionsResult.Success;
    }
}
