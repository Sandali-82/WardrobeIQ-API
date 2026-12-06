using FluentAssertions;
using System.Net;
using System.Net.Http.Json;
using WardrobeApi.Tests.TestHelpers;

namespace WardrobeApi.Tests.IntegrationTests;

// Covers the ConfirmEmail flow (happy path + negative cases) and the
// "email provider is down" scenario at integration level.
//
// These tests only rely on behaviour already proven elsewhere:
//  - an unconfirmed user gets 401 on login
//  - a confirmed user gets a token on login
// so they don't depend on the exact status code ConfirmEmail returns.
public class AuthEmailConfirmationTests : IClassFixture<CustomWebApplicationFactory>
{
    private const string Password = "password123";

    private readonly HttpClient _client;
    private readonly CustomWebApplicationFactory _factory;

    public AuthEmailConfirmationTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
        _factory.FakeEmailService.ThrowOnSend = false;
    }

    private async Task<(string Email, string ConfirmLink)> RegisterAsync()
    {
        var email = $"test_{Guid.NewGuid():N}@example.com";
        var response = await _client.PostAsJsonAsync("/api/auth/register",
            new { name = "Test User", email, password = Password });
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var link = _factory.FakeEmailService.SentEmails.Last(e => e.ToEmail == email).ConfirmLink;
        return (email, link);
    }

    private Task<HttpResponseMessage> LoginAsync(string email) =>
        _client.PostAsJsonAsync("/api/auth/login", new { email, password = Password });

    [Fact]
    public async Task Register_SendsConfirmationEmailWithALinkToTheRegisteredAddress()
    {
        var (email, link) = await RegisterAsync();

        link.Should().NotBeNullOrWhiteSpace();
        _factory.FakeEmailService.SentEmails.Should().Contain(e => e.ToEmail == email);
    }

    [Fact]
    public async Task Login_BeforeConfirmingEmail_ReturnsUnauthorized()
    {
        var (email, _) = await RegisterAsync();

        var response = await LoginAsync(email);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task ConfirmEmail_WithValidLink_AllowsLogin()
    {
        var (email, link) = await RegisterAsync();

        await _client.GetAsync(new Uri(link).PathAndQuery);
        var loginResponse = await LoginAsync(email);

        loginResponse.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task ConfirmEmail_WithTamperedLink_DoesNotConfirmAccount()
    {
        var (email, link) = await RegisterAsync();

        // Appending characters changes whichever value is last in the
        // query string (token), so the link no longer matches what was issued.
        var tamperedPathAndQuery = new Uri(link).PathAndQuery + "tampered";
        var confirmResponse = await _client.GetAsync(tamperedPathAndQuery);
        var loginResponse = await LoginAsync(email);

        ((int)confirmResponse.StatusCode).Should().BeLessThan(500, "bad input must not crash the endpoint");
        loginResponse.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task ConfirmEmail_WithMissingTokenAndParameters_DoesNotConfirmAccountOrCrash()
    {
        var (email, link) = await RegisterAsync();

        // Same endpoint path, but with the whole query string removed.
        var pathOnly = new Uri(link).AbsolutePath;
        var confirmResponse = await _client.GetAsync(pathOnly);
        var loginResponse = await LoginAsync(email);

        ((int)confirmResponse.StatusCode).Should().BeLessThan(500);
        loginResponse.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task ConfirmEmail_UsingTheSameLinkTwice_DoesNotBreakTheAccount()
    {
        var (email, link) = await RegisterAsync();
        var pathAndQuery = new Uri(link).PathAndQuery;

        await _client.GetAsync(pathAndQuery);
        var secondResponse = await _client.GetAsync(pathAndQuery);
        var loginResponse = await LoginAsync(email);

        ((int)secondResponse.StatusCode).Should().BeLessThan(500);
        loginResponse.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Register_WhenEmailProviderFails_StillReturnsOkAndCreatesTheUser()
    {
        var email = $"test_{Guid.NewGuid():N}@example.com";
        try
        {
            _factory.FakeEmailService.ThrowOnSend = true;

            var first = await _client.PostAsJsonAsync("/api/auth/register",
                new { name = "Test User", email, password = Password });
            var second = await _client.PostAsJsonAsync("/api/auth/register",
                new { name = "Test User", email, password = Password });

            first.StatusCode.Should().Be(HttpStatusCode.OK);
            // The user row was saved even though the email failed, so the
            // same address is now taken.
            second.StatusCode.Should().Be(HttpStatusCode.Conflict);
        }
        finally
        {
            _factory.FakeEmailService.ThrowOnSend = false;
        }
    }
}
