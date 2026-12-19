using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Driver;
using System.Net;
using System.Net.Http.Json;
using System.Web;
using WardrobeApi.Models;
using WardrobeApi.Services;
using WardrobeApi.Tests.TestHelpers;

namespace WardrobeApi.Tests.IntegrationTests;

public class EmailConfirmationIntegrationTests
    : IClassFixture<CustomWebApplicationFactory>
{
    private readonly HttpClient _client;
    private readonly CustomWebApplicationFactory _factory;

    public EmailConfirmationIntegrationTests(
        CustomWebApplicationFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    private async Task<(string Email, string UserId, string InitialLink)>
        RegisterUnconfirmedUserAsync()
    {
        var email = $"confirm_{Guid.NewGuid():N}@example.com";

        var response = await _client.PostAsJsonAsync(
            "/api/auth/register",
            new
            {
                name = "Confirmation Test User",
                email,
                password = "password123"
            });

        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var link = _factory.FakeEmailService.SentEmails
            .Last(e => e.ToEmail == email)
            .ConfirmLink;

        var query = HttpUtility.ParseQueryString(new Uri(link).Query);
        var userId = query["userId"];

        userId.Should().NotBeNullOrWhiteSpace();

        return (email, userId!, link);
    }

    private async Task MakeResendAvailableAsync(string userId)
    {
        var db = _factory.Services.GetRequiredService<MongoDbContext>();

        var result = await db.Users.UpdateOneAsync(
            u => u.Id == userId,
            Builders<User>.Update.Set(
                u => u.EmailConfirmationLastSentAt,
                DateTime.UtcNow.AddMinutes(-2)));

        result.MatchedCount.Should().Be(1);
    }

    private static string GetToken(string link)
    {
        var query = HttpUtility.ParseQueryString(new Uri(link).Query);
        return query["token"]!;
    }

    // Two simultaneous confirmation requests must not both succeed.
    [Fact]
    public async Task ConfirmEmail_ConcurrentRequests_OnlyOneSucceeds()
    {
        var (_, userId, initialLink) =
            await RegisterUnconfirmedUserAsync();

        var path = new Uri(initialLink).PathAndQuery;

        var responses = await Task.WhenAll(
            _client.GetAsync(path),
            _client.GetAsync(path));

        var bodies = await Task.WhenAll(
            responses.Select(r => r.Content.ReadAsStringAsync()));

        foreach (var response in responses)
        {
            var body = await response.Content.ReadAsStringAsync();

            response.StatusCode.Should().Be(
                HttpStatusCode.OK,
                $"API response: {body}");
        }

        bodies.Count(b => b.Contains(
            "Email confirmed!",
            StringComparison.Ordinal)).Should().Be(1);

        bodies.Count(b => b.Contains(
            "Link invalid or expired",
            StringComparison.Ordinal)).Should().Be(1);

        foreach (var response in responses)
            response.Dispose();

        var db = _factory.Services.GetRequiredService<MongoDbContext>();

        var user = await db.Users
            .Find(u => u.Id == userId)
            .FirstOrDefaultAsync();

        user.Should().NotBeNull();
        user!.EmailConfirmed.Should().BeTrue();
        user.EmailConfirmationTokenHash.Should().BeNull();
        user.EmailConfirmationTokenExpiresAt.Should().BeNull();
        user.EmailConfirmationLastSentAt.Should().BeNull();
    }

    // Concurrent resend requests must issue only one new token/email.
    [Fact]
    public async Task ResendConfirmation_ConcurrentRequests_OnlyOneTokenIsIssued()
    {
        var (email, userId, _) =
            await RegisterUnconfirmedUserAsync();

        await MakeResendAvailableAsync(userId);

        var responses = await Task.WhenAll(
            _client.PostAsJsonAsync(
                "/api/auth/resend-confirmation",
                new { email }),

            _client.PostAsJsonAsync(
                "/api/auth/resend-confirmation",
                new { email })
        );

        responses.Should().OnlyContain(
            r => r.StatusCode == HttpStatusCode.OK);

        foreach (var response in responses)
            response.Dispose();

        // One initial registration email + exactly one resend email.
        var sentEmails = _factory.FakeEmailService.SentEmails
            .Where(e => e.ToEmail == email)
            .ToList();

        sentEmails.Should().HaveCount(2);

        var latestToken = GetToken(sentEmails.Last().ConfirmLink);

        var db = _factory.Services.GetRequiredService<MongoDbContext>();

        var user = await db.Users
            .Find(u => u.Id == userId)
            .FirstOrDefaultAsync();

        user.Should().NotBeNull();

        user!.EmailConfirmationTokenHash.Should()
            .Be(PasswordResetToken.Hash(latestToken));

        user.EmailConfirmed.Should().BeFalse();
    }

    // Once a new token is issued, the previous token must no longer work.
    [Fact]
    public async Task ResendConfirmation_InvalidatesOldToken_AndNewTokenWorks()
    {
        var (email, userId, oldLink) =
            await RegisterUnconfirmedUserAsync();

        await MakeResendAvailableAsync(userId);

        var resendResponse = await _client.PostAsJsonAsync(
            "/api/auth/resend-confirmation",
            new { email });

        var responseBody =
            await resendResponse.Content.ReadAsStringAsync();

        resendResponse.StatusCode.Should().Be(
            HttpStatusCode.OK,
            $"API response: {responseBody}");
        resendResponse.Dispose();

        var links = _factory.FakeEmailService.SentEmails
            .Where(e => e.ToEmail == email)
            .ToList();

        links.Should().HaveCount(2);

        var newLink = links.Last().ConfirmLink;

        GetToken(newLink).Should().NotBe(GetToken(oldLink));

        // Old link must now fail.
        var oldResponse = await _client.GetAsync(
            new Uri(oldLink).PathAndQuery);

        var oldBody = await oldResponse.Content.ReadAsStringAsync();

        oldResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        oldBody.Should().Contain("Link invalid or expired");

        oldResponse.Dispose();

        var db = _factory.Services.GetRequiredService<MongoDbContext>();

        var userBeforeNewConfirmation = await db.Users
            .Find(u => u.Id == userId)
            .FirstOrDefaultAsync();

        userBeforeNewConfirmation.Should().NotBeNull();
        userBeforeNewConfirmation!.EmailConfirmed.Should().BeFalse();

        // New link must work.
        var newResponse = await _client.GetAsync(
            new Uri(newLink).PathAndQuery);

        var newBody = await newResponse.Content.ReadAsStringAsync();

        newResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        newBody.Should().Contain("Email confirmed!");

        newResponse.Dispose();

        var confirmedUser = await db.Users
            .Find(u => u.Id == userId)
            .FirstOrDefaultAsync();

        confirmedUser.Should().NotBeNull();
        confirmedUser!.EmailConfirmed.Should().BeTrue();
        confirmedUser.EmailConfirmationTokenHash.Should().BeNull();
    }
}
