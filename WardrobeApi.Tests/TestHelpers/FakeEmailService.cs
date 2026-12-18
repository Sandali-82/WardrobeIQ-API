
using WardrobeApi.Services;

namespace WardrobeApi.Tests.TestHelpers;

// Test double for IEmailService.
// Tests never call the real Brevo API.
public class FakeEmailService : IEmailService
{
    public List<(string ToEmail, string ConfirmLink)> SentEmails { get; } = new();

    public List<(string ToEmail, string ResetLink)> SentResetEmails { get; } = new();

    // Email-change confirmation emails.
    // Tests use the captured link to verify the confirmation flow.
    public List<(string ToEmail, string ConfirmLink)> SentEmailChangeEmails { get; } = new();

    // Simulates an email provider failure.
    public bool ThrowOnSend { get; set; } = false;

    public Task SendConfirmationEmailAsync(
        string toEmail,
        string confirmLink)
    {
        if (ThrowOnSend)
            throw new InvalidOperationException("Simulated email provider failure.");

        SentEmails.Add((toEmail, confirmLink));
        return Task.CompletedTask;
    }

    public Task SendPasswordResetEmailAsync(
        string toEmail,
        string resetLink)
    {
        if (ThrowOnSend)
            throw new InvalidOperationException("Simulated email provider failure.");

        SentResetEmails.Add((toEmail, resetLink));
        return Task.CompletedTask;
    }

    public Task SendEmailChangeConfirmationAsync(
        string toEmail,
        string confirmLink)
    {
        if (ThrowOnSend)
            throw new InvalidOperationException("Simulated email provider failure.");

        SentEmailChangeEmails.Add((toEmail, confirmLink));
        return Task.CompletedTask;
    }
}
