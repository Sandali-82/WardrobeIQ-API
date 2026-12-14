using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using System.Net;
using System.Net.Http.Json;
using WardrobeApi.Repositories;
using WardrobeApi.Services;
using WardrobeApi.Tests.TestHelpers;

namespace WardrobeApi.Tests.IntegrationTests;

// Covers the forgot-password / reset-password flow through the real
// pipeline: the reset link is read from the fake email service, exactly
// as a user would read it from their inbox.
public class AuthPasswordResetTests : IClassFixture<CustomWebApplicationFactory>
{
    private const string Password = "password123";
    private const string NewPassword = "brand-new-password";

    private readonly HttpClient _client;
    private readonly CustomWebApplicationFactory _factory;

    public AuthPasswordResetTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
        _factory.FakeEmailService.ThrowOnSend = false;
    }

    private async Task<string> CreateConfirmedUserAsync()
    {
        var (_, email) = await AuthTestHelper.RegisterAndLoginAsync(_client, _factory);
        return email;
    }

    private Task<HttpResponseMessage> ForgotAsync(string email) =>
        _client.PostAsJsonAsync("/api/auth/forgot-password", new { email });

    private Task<HttpResponseMessage> ResetAsync(string email, string token, string newPassword) =>
        _client.PostAsJsonAsync("/api/auth/reset-password", new { email, token, newPassword });

    private Task<HttpResponseMessage> LoginAsync(string email, string password) =>
        _client.PostAsJsonAsync("/api/auth/login", new { email, password });

    private string LatestResetLink(string email) =>
        _factory.FakeEmailService.SentResetEmails.Last(e => e.ToEmail == email).ResetLink;

    private string LatestResetToken(string email) =>
        System.Web.HttpUtility.ParseQueryString(new Uri(LatestResetLink(email)).Query)["token"]!;

    private int ResetEmailCount(string email) =>
        _factory.FakeEmailService.SentResetEmails.Count(e => e.ToEmail == email);

    // ---------- forgot-password ----------

    [Fact]
    public async Task ForgotPassword_ForRegisteredUser_SendsAResetEmail()
    {
        var email = await CreateConfirmedUserAsync();

        var response = await ForgotAsync(email);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        ResetEmailCount(email).Should().Be(1);
        LatestResetToken(email).Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task ForgotPassword_ForUnknownEmail_ReturnsOkAndSendsNothing()
    {
        var email = $"nobody_{Guid.NewGuid():N}@example.com";

        var response = await ForgotAsync(email);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        ResetEmailCount(email).Should().Be(0);
    }

    [Fact]
    public async Task ForgotPassword_GivesTheSameAnswerForKnownAndUnknownEmails()
    {
        var knownEmail = await CreateConfirmedUserAsync();
        var unknownEmail = $"nobody_{Guid.NewGuid():N}@example.com";

        var known = await ForgotAsync(knownEmail);
        var unknown = await ForgotAsync(unknownEmail);

        known.StatusCode.Should().Be(unknown.StatusCode);
        (await known.Content.ReadAsStringAsync()).Should().Be(await unknown.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task ForgotPassword_WithBlankEmail_ReturnsBadRequest()
    {
        var response = await ForgotAsync("   ");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task ForgotPassword_ForUnconfirmedUser_SendsNothing()
    {
        var email = $"test_{Guid.NewGuid():N}@example.com";
        await _client.PostAsJsonAsync("/api/auth/register",
            new { name = "Test User", email, password = Password });

        var response = await ForgotAsync(email);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        ResetEmailCount(email).Should().Be(0);
    }

    [Fact]
    public async Task ForgotPassword_RequestedTwiceInARow_SendsOnlyOneEmail()
    {
        var email = await CreateConfirmedUserAsync();

        await ForgotAsync(email);
        var second = await ForgotAsync(email);

        second.StatusCode.Should().Be(HttpStatusCode.OK);
        ResetEmailCount(email).Should().Be(1);
    }

    [Fact]
    public async Task ForgotPassword_WhenEmailProviderFails_StillReturnsOk()
    {
        var email = await CreateConfirmedUserAsync();
        try
        {
            _factory.FakeEmailService.ThrowOnSend = true;

            var response = await ForgotAsync(email);

            response.StatusCode.Should().Be(HttpStatusCode.OK);
        }
        finally
        {
            _factory.FakeEmailService.ThrowOnSend = false;
        }
    }

    // ---------- reset-password ----------

    [Fact]
    public async Task ResetPassword_WithValidToken_ChangesThePassword()
    {
        var email = await CreateConfirmedUserAsync();
        await ForgotAsync(email);

        var response = await ResetAsync(email, LatestResetToken(email), NewPassword);

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await LoginAsync(email, NewPassword)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await LoginAsync(email, Password)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task ResetPassword_UsingTheSameTokenTwice_FailsTheSecondTime()
    {
        var email = await CreateConfirmedUserAsync();
        await ForgotAsync(email);
        var token = LatestResetToken(email);

        var first = await ResetAsync(email, token, NewPassword);
        var second = await ResetAsync(email, token, "another-new-password");

        first.StatusCode.Should().Be(HttpStatusCode.NoContent);
        second.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await LoginAsync(email, NewPassword)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task ResetPassword_WithWrongToken_ReturnsBadRequestAndKeepsTheOldPassword()
    {
        var email = await CreateConfirmedUserAsync();
        await ForgotAsync(email);

        var response = await ResetAsync(email, "not-the-real-token", NewPassword);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await LoginAsync(email, Password)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task ResetPassword_WithATokenIssuedForAnotherUser_ReturnsBadRequest()
    {
        var owner = await CreateConfirmedUserAsync();
        var other = await CreateConfirmedUserAsync();
        await ForgotAsync(owner);

        var response = await ResetAsync(other, LatestResetToken(owner), NewPassword);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await LoginAsync(other, Password)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task ResetPassword_WithExpiredToken_ReturnsBadRequestAndKeepsTheOldPassword()
    {
        var email = await CreateConfirmedUserAsync();
        const string token = "known-test-token";

        // Store a token that expired a minute ago directly through the repository.
        using (var scope = _factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<IUserRepository>();
            var user = await users.GetByEmailAsync(email);
            await users.SetPasswordResetTokenAsync(
                user!.Id, PasswordResetToken.Hash(token), DateTime.UtcNow.AddMinutes(-1));
        }

        var response = await ResetAsync(email, token, NewPassword);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await LoginAsync(email, Password)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task ResetPassword_WithTooShortPassword_ReturnsBadRequestAndKeepsTheToken()
    {
        var email = await CreateConfirmedUserAsync();
        await ForgotAsync(email);
        var token = LatestResetToken(email);

        var tooShort = await ResetAsync(email, token, "short");
        var retry = await ResetAsync(email, token, NewPassword);

        tooShort.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        retry.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task ResetPassword_ForUnknownEmail_ReturnsBadRequest()
    {
        var response = await ResetAsync($"nobody_{Guid.NewGuid():N}@example.com", "token", NewPassword);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    // ---------- reset-password-redirect (the page opened from the email) ----------

    [Fact]
    public async Task ResetPasswordRedirect_WithValidLink_ReturnsAPageThatOpensTheApp()
    {
        var email = await CreateConfirmedUserAsync();
        await ForgotAsync(email);
        var link = LatestResetLink(email);

        var response = await _client.GetAsync(new Uri(link).PathAndQuery);
        var body = await response.Content.ReadAsStringAsync();

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.Should().Be("text/html");
        body.Should().Contain("wardrobeiq://reset-password");
        body.Should().Contain($"email={Uri.EscapeDataString(email)}");
        body.Should().Contain($"token={LatestResetToken(email)}");
    }

    [Fact]
    public async Task ResetPasswordRedirect_WithoutParameters_ShowsAnInvalidLinkPage()
    {
        var response = await _client.GetAsync("/api/auth/reset-password-redirect");
        var body = await response.Content.ReadAsStringAsync();

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        body.Should().Contain("Link invalid");
        body.Should().NotContain("wardrobeiq://");
    }

    [Fact]
    public async Task ResetPasswordRedirect_DoesNotEchoRawScriptFromTheQueryString()
    {
        var malicious = Uri.EscapeDataString("'><script>alert(1)</script>");

        var response = await _client.GetAsync(
            $"/api/auth/reset-password-redirect?email={malicious}&token=abc");
        var body = await response.Content.ReadAsStringAsync();

        body.Should().NotContain("<script>alert");
    }

    [Fact]
    public async Task ResetPasswordRedirect_AfterThePasswordWasReset_ShowsAnInvalidLinkPage()
    {
        var email = await CreateConfirmedUserAsync();
        await ForgotAsync(email);
        var link = LatestResetLink(email);
        await ResetAsync(email, LatestResetToken(email), NewPassword);

        var response = await _client.GetAsync(new Uri(link).PathAndQuery);
        var body = await response.Content.ReadAsStringAsync();

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        body.Should().Contain("Link invalid or expired");
        body.Should().NotContain("wardrobeiq://");
    }

    [Fact]
    public async Task ResetPasswordRedirect_WithAWrongToken_ShowsAnInvalidLinkPage()
    {
        var email = await CreateConfirmedUserAsync();
        await ForgotAsync(email);

        var response = await _client.GetAsync(
            $"/api/auth/reset-password-redirect?email={Uri.EscapeDataString(email)}&token=not-the-real-token");
        var body = await response.Content.ReadAsStringAsync();

        body.Should().Contain("Link invalid or expired");
        body.Should().NotContain("wardrobeiq://");
    }

    [Fact]
    public async Task ResetPasswordRedirect_WithAnExpiredToken_ShowsAnInvalidLinkPage()
    {
        var email = await CreateConfirmedUserAsync();
        const string token = "known-test-token";

        using (var scope = _factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<IUserRepository>();
            var user = await users.GetByEmailAsync(email);
            await users.SetPasswordResetTokenAsync(
                user!.Id, PasswordResetToken.Hash(token), DateTime.UtcNow.AddMinutes(-1));
        }

        var response = await _client.GetAsync(
            $"/api/auth/reset-password-redirect?email={Uri.EscapeDataString(email)}&token={token}");
        var body = await response.Content.ReadAsStringAsync();

        body.Should().Contain("Link invalid or expired");
        body.Should().NotContain("wardrobeiq://");
    }
}