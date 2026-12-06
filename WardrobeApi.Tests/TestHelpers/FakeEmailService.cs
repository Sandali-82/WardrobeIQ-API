using WardrobeApi.Services;

namespace WardrobeApi.Tests.TestHelpers;

// Test double for IEmailService - tests shouldn't hit the real Brevo API.
// Records every call so tests can assert an email "would have" been sent,
// without any real network traffic or dependency on external services.
public class FakeEmailService : IEmailService
{
    public List<(string ToEmail, string ConfirmLink)> SentEmails { get; } = new();

    // When true, every call throws - simulates the email provider being down.
    // Always reset this in a finally block, because the fake is shared by
    // every test in the same test class.
    public bool ThrowOnSend { get; set; } = false;

    public Task SendConfirmationEmailAsync(string toEmail, string confirmLink)
    {
        if (ThrowOnSend)
            throw new InvalidOperationException("Simulated email provider failure.");

        SentEmails.Add((toEmail, confirmLink));
        return Task.CompletedTask;
    }
}