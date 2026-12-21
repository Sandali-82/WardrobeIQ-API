using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace WardrobeApi.Services;

public interface IEmailService
{
    Task SendConfirmationEmailAsync(string toEmail, string confirmLink);
    Task SendPasswordResetEmailAsync(string toEmail, string resetLink);

    Task SendEmailChangeConfirmationAsync(string toEmail,string confirmLink);
}

// Uses Brevo's transactional email HTTP API (https://api.brevo.com) instead
// of SMTP. Render's free tier blocks outbound SMTP ports (25/465/587), but
// this goes over plain HTTPS (port 443), so it works there without needing
// a paid instance.
public class EmailService : IEmailService
{
    private readonly IConfiguration _config;
    private readonly HttpClient _httpClient;

    public EmailService(IConfiguration config, HttpClient httpClient)
    {
        _config = config;
        _httpClient = httpClient;
    }

    public Task SendConfirmationEmailAsync(string toEmail, string confirmLink)
    {
        var htmlContent = $@"
            <div style='font-family: sans-serif; max-width: 480px; margin: 0 auto;'>
                <h2 style='color: #D4AF6A;'>Welcome to WardrobeIQ</h2>
                <p>Tap the button below to confirm your email and start using the app.</p>
                <a href='{confirmLink}'
                   style='display: inline-block; padding: 12px 24px; background: #D4AF6A;
                          color: #1A1418; text-decoration: none; border-radius: 8px; font-weight: bold;'>
                    Confirm Email
                </a>
                <p style='color: #888; font-size: 13px; margin-top: 24px;'>
                    If the button doesn't work, copy and paste this link into your browser: {confirmLink}
                </p>
            </div>";

        return SendAsync(toEmail, "Confirm your WardrobeIQ account", htmlContent);
    }

    public Task SendEmailChangeConfirmationAsync(
    string toEmail,
    string confirmLink)
    {
        var safeConfirmLink =
            HtmlEncoder.Default.Encode(confirmLink);

        var htmlContent = $@"
        <html>
        <body>
            <h2>Confirm Your New Email Address</h2>
            <p>You requested to change your WardrobeIQ email address.</p>
            <p>Click the link below to confirm your new email:</p>
            <a href=""{safeConfirmLink}"">Confirm Email Address</a>
            <p>This link will expire in 30 minutes.</p>
            <p>If you did not request this change, you can ignore this email.</p>
        </body>
        </html>";

        return SendAsync(
            toEmail,
            "Confirm Your New WardrobeIQ Email Address",
            htmlContent);
    }

    public Task SendPasswordResetEmailAsync(string toEmail, string resetLink)
    {
        var safeLink = WebUtility.HtmlEncode(resetLink);

        var htmlContent = $@"
            <div style='font-family: sans-serif; max-width: 480px; margin: 0 auto;'>
                <h2 style='color: #D4AF6A;'>Reset your WardrobeIQ password</h2>
                <p>We received a request to reset your password. Tap the button below to choose a new one.
                   This link expires in 30 minutes.</p>
                <a href='{safeLink}'
                   style='display: inline-block; padding: 12px 24px; background: #D4AF6A;
                          color: #1A1418; text-decoration: none; border-radius: 8px; font-weight: bold;'>
                    Reset Password
                </a>
                <p style='color: #888; font-size: 13px; margin-top: 24px;'>
                    If you didn't request this, you can safely ignore this email - your password won't change.
                </p>
            </div>";

        return SendAsync(toEmail, "Reset your WardrobeIQ password", htmlContent);
    }

    private async Task SendAsync(string toEmail, string subject, string htmlContent)
    {
        var senderName = _config["EmailSettings:SenderName"] ?? "WardrobeIQ";
        var senderEmail = _config["EmailSettings:SenderEmail"];
        var apiKey = _config["EmailSettings:BrevoApiKey"];

        var payload = new
        {
            sender = new { name = senderName, email = senderEmail },
            to = new[] { new { email = toEmail } },
            subject,
            htmlContent
        };

        var request = new HttpRequestMessage(HttpMethod.Post, "https://api.brevo.com/v3/smtp/email")
        {
            Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
        };
        request.Headers.TryAddWithoutValidation("api-key", apiKey);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        var response = await _httpClient.SendAsync(request);

        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException(
                $"Brevo API returned HTTP {(int)response.StatusCode}.",
                null,
                response.StatusCode);
        }
    }
}