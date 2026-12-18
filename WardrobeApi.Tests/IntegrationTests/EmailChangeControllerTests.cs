
using FluentAssertions;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Driver;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using WardrobeApi.Models;
using WardrobeApi.Services;
using WardrobeApi.Tests.TestHelpers;

namespace WardrobeApi.Tests.IntegrationTests;

public class EmailChangeControllerTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly HttpClient _client;
    private readonly CustomWebApplicationFactory _factory;

    private const string TestPassword = "TestPassword123!";

    public EmailChangeControllerTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    private async Task<string> CreateConfirmedUserAsync()
    {
        var email = $"email-change-{Guid.NewGuid():N}@example.com";

        // Register a test user.
        var registerResponse = await _client.PostAsJsonAsync(
            "/api/auth/register",
            new
            {
                name = "Email Change Test",
                email,
                password = TestPassword
            });

        registerResponse.StatusCode.Should().Be(
            HttpStatusCode.OK,
            await registerResponse.Content.ReadAsStringAsync());

        // Get the confirmation link captured by FakeEmailService.
        var confirmationEmail = _factory.FakeEmailService.SentEmails
            .Last(x => x.ToEmail == email);

        var confirmationUri = new Uri(confirmationEmail.ConfirmLink);
        var query = QueryHelpers.ParseQuery(confirmationUri.Query);

        var confirmationToken = query["token"].ToString();

        // Confirm the registered account.
        var confirmResponse = await _client.GetAsync(
            confirmationUri.PathAndQuery);

        confirmResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        confirmationToken.Should().NotBeNullOrWhiteSpace();

        // Login and obtain JWT.
        var loginResponse = await _client.PostAsJsonAsync(
            "/api/auth/login",
            new
            {
                email,
                password = TestPassword
            });

        loginResponse.StatusCode.Should().Be(
            HttpStatusCode.OK,
            await loginResponse.Content.ReadAsStringAsync());

        var loginBody =
            await loginResponse.Content.ReadFromJsonAsync<JsonElement>();

        var jwt = loginBody.GetProperty("token").GetString();

        jwt.Should().NotBeNullOrWhiteSpace();

        _client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", jwt);

        // Find the registered user's database ID.
        using var scope = _factory.Services.CreateScope();

        var db = scope.ServiceProvider.GetRequiredService<MongoDbContext>();

        var user = await db.Users
            .Find(u => u.Email == email)
            .FirstOrDefaultAsync();

        user.Should().NotBeNull();

        return user!.Id;
    }

    private async Task<User> GetUserAsync(string userId)
    {
        using var scope = _factory.Services.CreateScope();

        var db = scope.ServiceProvider.GetRequiredService<MongoDbContext>();

        var user = await db.Users
            .Find(u => u.Id == userId)
            .FirstOrDefaultAsync();

        user.Should().NotBeNull();

        return user!;
    }

    [Fact]
    public async Task RequestEmailChange_WithIncorrectCurrentPassword_ReturnsBadRequest()
    {
        // Arrange
        var userId = await CreateConfirmedUserAsync();
        var userBefore = await GetUserAsync(userId);

        var newEmail = $"new-email-{Guid.NewGuid():N}@example.com";

        // Act
        var response = await _client.PostAsJsonAsync(
            "/api/auth/request-email-change",
            new
            {
                newEmail,
                currentPassword = "WrongPassword123!"
            });

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // No email-change confirmation email should be sent.
        _factory.FakeEmailService.SentEmailChangeEmails
            .Should()
            .NotContain(x => x.ToEmail == newEmail);

        // Existing email must remain unchanged.
        var userAfter = await GetUserAsync(userId);

        userAfter.Email.Should().Be(userBefore.Email);
        userAfter.PendingEmail.Should().BeNull();
        userAfter.EmailChangeTokenHash.Should().BeNull();
        userAfter.EmailChangeTokenExpiresAt.Should().BeNull();
    }

    [Fact]
    public async Task EmailChange_WithValidConfirmation_UpdatesEmailAndConsumesToken()
    {
        // Arrange
        var userId = await CreateConfirmedUserAsync();
        var userBefore = await GetUserAsync(userId);

        var originalEmail = userBefore.Email;
        var newEmail = $"new-email-{Guid.NewGuid():N}@example.com";

        // Act - request the email change.
        var requestResponse = await _client.PostAsJsonAsync(
            "/api/auth/request-email-change",
            new
            {
                newEmail,
                currentPassword = TestPassword
            });

        requestResponse.StatusCode.Should().Be(
            HttpStatusCode.OK,
            await requestResponse.Content.ReadAsStringAsync());

        // Retrieve the confirmation email.
        var confirmationEmail = _factory.FakeEmailService.SentEmailChangeEmails
            .Last(x => x.ToEmail == newEmail);

        var confirmationUri = new Uri(confirmationEmail.ConfirmLink);
        var query = QueryHelpers.ParseQuery(confirmationUri.Query);

        var token = query["token"].ToString();
        var confirmationUserId = query["userId"].ToString();

        token.Should().NotBeNullOrWhiteSpace();
        confirmationUserId.Should().Be(userId);

        // Verify that the actual email has NOT changed yet.
        var userAfterRequest = await GetUserAsync(userId);

        userAfterRequest.Email.Should().Be(originalEmail);
        userAfterRequest.PendingEmail.Should().Be(newEmail);

        // The raw token must not be stored in the database.
        userAfterRequest.EmailChangeTokenHash.Should().NotBeNullOrWhiteSpace();
        userAfterRequest.EmailChangeTokenHash.Should().NotBe(token);

        userAfterRequest.EmailChangeTokenExpiresAt.Should().NotBeNull();

        // GET confirmation page.
        var getResponse = await _client.GetAsync(
            confirmationUri.PathAndQuery);

        getResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        // GET must not change the actual email.
        var userAfterGet = await GetUserAsync(userId);

        userAfterGet.Email.Should().Be(originalEmail);
        userAfterGet.PendingEmail.Should().Be(newEmail);

        // POST confirmation - this is the operation that changes the email.
        var formData = new Dictionary<string, string>
        {
            ["userId"] = userId,
            ["token"] = token
        };

        var postResponse = await _client.PostAsync(
            "/api/auth/confirm-email-change",
            new FormUrlEncodedContent(formData));

        postResponse.StatusCode.Should().Be(
            HttpStatusCode.OK,
            await postResponse.Content.ReadAsStringAsync());

        // Assert - email has now changed.
        var userAfterConfirmation = await GetUserAsync(userId);

        userAfterConfirmation.Email.Should().Be(newEmail);

        // Pending verification data must be cleared.
        userAfterConfirmation.PendingEmail.Should().BeNull();
        userAfterConfirmation.EmailChangeTokenHash.Should().BeNull();
        userAfterConfirmation.EmailChangeTokenExpiresAt.Should().BeNull();

        // Try to reuse the same confirmation token.
        var reuseResponse = await _client.PostAsync(
            "/api/auth/confirm-email-change",
            new FormUrlEncodedContent(formData));

        var reuseContent = await reuseResponse.Content.ReadAsStringAsync();

        reuseContent.ToLowerInvariant().Should().Contain("invalid");

        // Reusing the token must not change the account again.
        var userAfterReuse = await GetUserAsync(userId);

        userAfterReuse.Email.Should().Be(newEmail);
        userAfterReuse.PendingEmail.Should().BeNull();
        userAfterReuse.EmailChangeTokenHash.Should().BeNull();
    }

    [Fact]
    public async Task EmailChange_WithInvalidToken_DoesNotUpdateEmail()
    {
        // Arrange
        var userId = await CreateConfirmedUserAsync();
        var originalEmail = (await GetUserAsync(userId)).Email;

        var newEmail = $"invalid-token-{Guid.NewGuid():N}@example.com";

        var requestResponse = await _client.PostAsJsonAsync(
            "/api/auth/request-email-change",
            new
            {
                newEmail,
                currentPassword = TestPassword
            });

        requestResponse.StatusCode.Should().Be(
            HttpStatusCode.OK,
            await requestResponse.Content.ReadAsStringAsync());

        var confirmationEmail = _factory.FakeEmailService.SentEmailChangeEmails
            .Last(x => x.ToEmail == newEmail);

        var confirmationUri = new Uri(confirmationEmail.ConfirmLink);
        var query = QueryHelpers.ParseQuery(confirmationUri.Query);

        var validToken = query["token"].ToString();

        // Change the token so that it no longer matches the stored hash.
        var invalidToken = validToken + "tampered";

        // Act
        var response = await _client.PostAsync(
            "/api/auth/confirm-email-change",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["userId"] = userId,
                ["token"] = invalidToken
            }));

        var responseContent = await response.Content.ReadAsStringAsync();

        // Assert
        var responseText = responseContent.ToLowerInvariant();

        (responseText.Contains("invalid") || responseText.Contains("expired"))
            .Should()
            .BeTrue("an invalid token should be rejected");

        var userAfter = await GetUserAsync(userId);

        userAfter.Email.Should().Be(originalEmail);
        userAfter.PendingEmail.Should().Be(newEmail);
        userAfter.EmailChangeTokenHash.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task EmailChange_WithExpiredToken_DoesNotUpdateEmail()
    {
        // Arrange
        var userId = await CreateConfirmedUserAsync();
        var originalEmail = (await GetUserAsync(userId)).Email;

        var newEmail = $"expired-token-{Guid.NewGuid():N}@example.com";

        var requestResponse = await _client.PostAsJsonAsync(
            "/api/auth/request-email-change",
            new
            {
                newEmail,
                currentPassword = TestPassword
            });

        requestResponse.StatusCode.Should().Be(
            HttpStatusCode.OK,
            await requestResponse.Content.ReadAsStringAsync());

        var confirmationEmail = _factory.FakeEmailService.SentEmailChangeEmails
            .Last(x => x.ToEmail == newEmail);

        var confirmationUri = new Uri(confirmationEmail.ConfirmLink);
        var query = QueryHelpers.ParseQuery(confirmationUri.Query);

        var token = query["token"].ToString();

        // Simulate an expired token directly in the isolated test database.
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MongoDbContext>();

            var updateResult = await db.Users.UpdateOneAsync(
                Builders<User>.Filter.Eq(u => u.Id, userId),
                Builders<User>.Update.Set(
                    u => u.EmailChangeTokenExpiresAt,
                    DateTime.UtcNow.AddMinutes(-1)));

            updateResult.ModifiedCount.Should().Be(1);
        }

        // Act
        var response = await _client.PostAsync(
            "/api/auth/confirm-email-change",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["userId"] = userId,
                ["token"] = token
            }));

        var responseContent = await response.Content.ReadAsStringAsync();

        // Assert
        var responseText = responseContent.ToLowerInvariant();

        (responseText.Contains("invalid") || responseText.Contains("expired"))
            .Should()
            .BeTrue("an expired token should be rejected");

        var userAfter = await GetUserAsync(userId);

        userAfter.Email.Should().Be(originalEmail);
        userAfter.PendingEmail.Should().Be(newEmail);
        userAfter.EmailChangeTokenHash.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task EmailChange_WhenPendingEmailIsTakenBeforeConfirmation_RejectsChange()
    {
        // Arrange - first user requests an email change.
        var firstUserId = await CreateConfirmedUserAsync();
        var originalEmail = (await GetUserAsync(firstUserId)).Email;

        var newEmail = $"claimed-email-{Guid.NewGuid():N}@example.com";

        var requestResponse = await _client.PostAsJsonAsync(
            "/api/auth/request-email-change",
            new
            {
                newEmail,
                currentPassword = TestPassword
            });

        requestResponse.StatusCode.Should().Be(
            HttpStatusCode.OK,
            await requestResponse.Content.ReadAsStringAsync());

        var confirmationEmail = _factory.FakeEmailService.SentEmailChangeEmails
            .Last(x => x.ToEmail == newEmail);

        var confirmationUri = new Uri(confirmationEmail.ConfirmLink);
        var query = QueryHelpers.ParseQuery(confirmationUri.Query);

        var token = query["token"].ToString();

        // Create a second confirmed user.
        var secondUserId = await CreateConfirmedUserAsync();

        // Simulate another user claiming the pending email after the request.
        // This update happens only in the isolated Mongo2Go test database.
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MongoDbContext>();

            var updateResult = await db.Users.UpdateOneAsync(
                Builders<User>.Filter.Eq(u => u.Id, secondUserId),
                Builders<User>.Update.Set(u => u.Email, newEmail));

            updateResult.ModifiedCount.Should().Be(1);
        }

        // Act - the first user's confirmation should now be rejected.
        var response = await _client.PostAsync(
            "/api/auth/confirm-email-change",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["userId"] = firstUserId,
                ["token"] = token
            }));

        var responseContent = await response.Content.ReadAsStringAsync();

        // Assert - the first user's email must not be changed.
        response.StatusCode.Should().NotBe(
            HttpStatusCode.InternalServerError,
            responseContent);

        var firstUserAfter = await GetUserAsync(firstUserId);

        firstUserAfter.Email.Should().Be(originalEmail);
        firstUserAfter.PendingEmail.Should().Be(newEmail);
        firstUserAfter.EmailChangeTokenHash.Should().NotBeNullOrWhiteSpace();

        // The second user must still own the new email.
        var secondUserAfter = await GetUserAsync(secondUserId);

        secondUserAfter.Email.Should().Be(newEmail);
    }


    [Fact]
    public async Task Register_WithEmailUsingDifferentCase_ReturnsConflict()
    {
        // Arrange
        var email = $"case-register-{Guid.NewGuid():N}@example.com";

        var firstResponse = await _client.PostAsJsonAsync(
            "/api/auth/register",
            new
            {
                name = "First User",
                email,
                password = TestPassword
            });

        firstResponse.StatusCode.Should().Be(
            HttpStatusCode.OK,
            await firstResponse.Content.ReadAsStringAsync());

        // Act - attempt registration using a different email casing.
        var secondResponse = await _client.PostAsJsonAsync(
            "/api/auth/register",
            new
            {
                name = "Second User",
                email = email.ToUpperInvariant(),
                password = TestPassword
            });

        // Assert
        secondResponse.StatusCode.Should().Be(
            HttpStatusCode.Conflict,
            await secondResponse.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Login_WithEmailUsingDifferentCase_Succeeds()
    {
        // Arrange
        var userId = await CreateConfirmedUserAsync();
        var user = await GetUserAsync(userId);

        // Act - login using uppercase email.
        var response = await _client.PostAsJsonAsync(
            "/api/auth/login",
            new
            {
                email = user.Email.ToUpperInvariant(),
                password = TestPassword
            });

        // Assert
        response.StatusCode.Should().Be(
            HttpStatusCode.OK,
            await response.Content.ReadAsStringAsync());

        var loginBody =
            await response.Content.ReadFromJsonAsync<JsonElement>();

        loginBody.GetProperty("token")
            .GetString()
            .Should()
            .NotBeNullOrWhiteSpace();

        loginBody.GetProperty("email")
            .GetString()
            .Should()
            .Be(user.Email);
    }

    [Fact]
    public async Task MongoDb_EnforcesCaseInsensitiveUniqueEmailIndex()
    {
        // Arrange
        using var scope = _factory.Services.CreateScope();

        var db = scope.ServiceProvider
            .GetRequiredService<MongoDbContext>();

        var email = $"unique-index-{Guid.NewGuid():N}@example.com";

        var firstUser = new User
        {
            Id = MongoDB.Bson.ObjectId.GenerateNewId().ToString(),
            Name = "First User",
            Email = email,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(TestPassword),
            EmailConfirmed = true
        };

        await db.Users.InsertOneAsync(firstUser);

        // Attempt to insert the same email with different casing.
        var duplicateUser = new User
        {
            Id = MongoDB.Bson.ObjectId.GenerateNewId().ToString(),
            Name = "Duplicate User",
            Email = email.ToUpperInvariant(),
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(TestPassword),
            EmailConfirmed = true
        };

        // Act
        Func<Task> act = async () =>
            await db.Users.InsertOneAsync(duplicateUser);


        // Assert - MongoDB itself must reject the duplicate.
        var exception = await act.Should()
            .ThrowAsync<MongoWriteException>();

        exception.Which.WriteError.Should().NotBeNull();

        exception.Which.WriteError!.Category.Should()
            .Be(ServerErrorCategory.DuplicateKey);

    }

}
