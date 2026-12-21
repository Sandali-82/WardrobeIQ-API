using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using System.Security.Claims;
using WardrobeApi.Controllers;
using Microsoft.Extensions.Logging.Abstractions;
using WardrobeApi.DTOs;
using WardrobeApi.Models;
using WardrobeApi.Repositories;
using WardrobeApi.Services;

namespace WardrobeApi.Tests.UnitTests.Controllers;

// True unit tests - every dependency is mocked with Moq, no database, no
// HTTP pipeline. Complements (doesn't replace) the AuthControllerTests
// integration tests, which exercise the real pipeline end-to-end.
public class AuthControllerUnitTests
{
    private readonly Mock<IUserRepository> _usersMock = new();
    private readonly Mock<IJwtService> _jwtMock = new();
    private readonly Mock<IEmailService> _emailMock = new();

    private AuthController CreateController(string? authenticatedUserId = null)
    {
        var controller = new AuthController(
            _usersMock.Object,
            _jwtMock.Object,
            _emailMock.Object,
            NullLogger<AuthController>.Instance);

        // Register/ConfirmEmail read Request.Scheme/Request.Host, so every
        // test needs a minimal HttpContext even if it doesn't care about auth.
        var httpContext = new DefaultHttpContext();

        if (authenticatedUserId != null)
        {
            var identity = new ClaimsIdentity(new[]
            {
                new Claim(ClaimTypes.NameIdentifier, authenticatedUserId)
            }, "TestAuth");
            httpContext.User = new ClaimsPrincipal(identity);
        }

        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
        return controller;
    }

    // ---------- Register ----------

    [Fact]
    public async Task Register_WithNewEmail_CreatesUserAndSendsConfirmationEmail()
    {
        _usersMock.Setup(r => r.GetByEmailAsync("new@example.com")).ReturnsAsync((User?)null);
        var controller = CreateController();

        var result = await controller.Register(
            new RegisterRequest(Name: "Test User", Email: "new@example.com", Password: "password123"));

        result.Should().BeOfType<OkObjectResult>();
        _usersMock.Verify(r => r.CreateAsync(It.Is<User>(u => u.Email == "new@example.com")), Times.Once);
        _emailMock.Verify(e => e.SendConfirmationEmailAsync("new@example.com", It.IsAny<string>()), Times.Once);
    }

    [Fact]
    public async Task Register_WithExistingEmail_ReturnsConflictAndDoesNotCreateUser()
    {
        _usersMock.Setup(r => r.GetByEmailAsync("taken@example.com"))
            .ReturnsAsync(new User { Id = "1", Name = "X", Email = "taken@example.com", PasswordHash = "h" });
        var controller = CreateController();

        var result = await controller.Register(
            new RegisterRequest(Name: "Test User", Email: "taken@example.com", Password: "password123"));

        result.Should().BeOfType<ConflictObjectResult>();
        _usersMock.Verify(r => r.CreateAsync(It.IsAny<User>()), Times.Never);
    }

    [Fact]
    public async Task Register_WhenEmailSendThrows_StillReturnsOk()
    {
        // Registration shouldn't fail just because the email provider had
        // a hiccup - this mirrors the try/catch in the controller.
        _usersMock.Setup(r => r.GetByEmailAsync(It.IsAny<string>())).ReturnsAsync((User?)null);
        _emailMock.Setup(e => e.SendConfirmationEmailAsync(It.IsAny<string>(), It.IsAny<string>()))
            .ThrowsAsync(new Exception("SMTP down"));
        var controller = CreateController();

        var result = await controller.Register(
            new RegisterRequest(Name: "Test User", Email: "new@example.com", Password: "password123"));

        result.Should().BeOfType<OkObjectResult>();
    }

    // ---------- Login ----------

    [Fact]
    public async Task Login_WithUnknownEmail_ReturnsUnauthorized()
    {
        _usersMock.Setup(r => r.GetByEmailAsync(It.IsAny<string>())).ReturnsAsync((User?)null);
        var controller = CreateController();

        var result = await controller.Login(new LoginRequest(Email: "nobody@example.com", Password: "password123"));

        result.Result.Should().BeOfType<UnauthorizedObjectResult>();
    }

    [Fact]
    public async Task Login_WithWrongPassword_ReturnsUnauthorized()
    {
        var hash = BCrypt.Net.BCrypt.HashPassword("correct-password");
        _usersMock.Setup(r => r.GetByEmailAsync("user@example.com")).ReturnsAsync(
            new User { Id = "1", Name = "X", Email = "user@example.com", PasswordHash = hash, EmailConfirmed = true });
        var controller = CreateController();

        var result = await controller.Login(new LoginRequest(Email: "user@example.com", Password: "wrong-password"));

        result.Result.Should().BeOfType<UnauthorizedObjectResult>();
    }

    [Fact]
    public async Task Login_WithUnconfirmedEmail_ReturnsUnauthorizedAndNeverCallsJwtService()
    {
        var hash = BCrypt.Net.BCrypt.HashPassword("password123");
        _usersMock.Setup(r => r.GetByEmailAsync("user@example.com")).ReturnsAsync(
            new User { Id = "1", Name = "X", Email = "user@example.com", PasswordHash = hash, EmailConfirmed = false });
        var controller = CreateController();

        var result = await controller.Login(new LoginRequest(Email: "user@example.com", Password: "password123"));

        result.Result.Should().BeOfType<UnauthorizedObjectResult>();
        _jwtMock.Verify(j => j.GenerateToken(It.IsAny<User>()), Times.Never);
    }

    [Fact]
    public async Task Login_WithValidConfirmedCredentials_ReturnsTokenFromJwtService()
    {
        var hash = BCrypt.Net.BCrypt.HashPassword("password123");
        var user = new User { Id = "1", Name = "Test User", Email = "user@example.com", PasswordHash = hash, EmailConfirmed = true };
        _usersMock.Setup(r => r.GetByEmailAsync("user@example.com")).ReturnsAsync(user);
        _jwtMock.Setup(j => j.GenerateToken(user)).Returns("fake-jwt-token");
        var controller = CreateController();

        var result = await controller.Login(new LoginRequest(Email: "user@example.com", Password: "password123"));

        var ok = result.Result.Should().BeOfType<OkObjectResult>().Subject;
        var response = ok.Value.Should().BeOfType<AuthResponse>().Subject;
        response.Token.Should().Be("fake-jwt-token");
    }

    // ---------- UpdateProfile ----------

    [Fact]
    public async Task UpdateProfile_WithNoFieldsProvided_ReturnsBadRequest()
    {
        var controller = CreateController(authenticatedUserId: "1");

        var result = await controller.UpdateProfile(new UpdateProfileRequest(Name: null, Email: null));

        result.Result.Should().BeOfType<BadRequestObjectResult>();
    }

    [Fact]
    public async Task UpdateProfile_ChangingToEmailInUseByAnotherUser_ReturnsConflict()
    {
        var user = new User { Id = "1", Name = "X", Email = "old@example.com", PasswordHash = "h" };
        _usersMock.Setup(r => r.GetByIdAsync("1")).ReturnsAsync(user);
        _usersMock.Setup(r => r.EmailInUseByAnotherUserAsync("taken@example.com", "1")).ReturnsAsync(true);
        var controller = CreateController(authenticatedUserId: "1");

        var result = await controller.UpdateProfile(new UpdateProfileRequest(Name: null, Email: "taken@example.com"));

        result.Result.Should().BeOfType<ConflictObjectResult>();
        _usersMock.Verify(r => r.UpdateProfileAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task UpdateProfile_WithValidNewName_UpdatesAndReturnsIt()
    {
        var user = new User { Id = "1", Name = "Old Name", Email = "user@example.com", PasswordHash = "h" };
        _usersMock.Setup(r => r.GetByIdAsync("1")).ReturnsAsync(user);
        var controller = CreateController(authenticatedUserId: "1");

        var result = await controller.UpdateProfile(new UpdateProfileRequest(Name: "New Name", Email: null));

        var ok = result.Result.Should().BeOfType<OkObjectResult>().Subject;
        var response = ok.Value.Should().BeOfType<UpdateProfileResponse>().Subject;
        response.Name.Should().Be("New Name");
        _usersMock.Verify(r => r.UpdateProfileAsync("1", "New Name", null), Times.Once);
    }

    // ---------- ChangePassword ----------

    [Fact]
    public async Task ChangePassword_WithTooShortNewPassword_ReturnsBadRequest()
    {
        var controller = CreateController(authenticatedUserId: "1");

        var result = await controller.ChangePassword(new ChangePasswordRequest(CurrentPassword: "current", NewPassword: "short"));

        result.Should().BeOfType<BadRequestObjectResult>();
    }

    [Fact]
    public async Task ChangePassword_WithWrongCurrentPassword_ReturnsBadRequest()
    {
        var hash = BCrypt.Net.BCrypt.HashPassword("actual-current-password");
        var user = new User { Id = "1", Name = "X", Email = "user@example.com", PasswordHash = hash };
        _usersMock.Setup(r => r.GetByIdAsync("1")).ReturnsAsync(user);
        var controller = CreateController(authenticatedUserId: "1");

        var result = await controller.ChangePassword(
            new ChangePasswordRequest(CurrentPassword: "wrong-current-password", NewPassword: "new-password-123"));

        result.Should().BeOfType<BadRequestObjectResult>();
        _usersMock.Verify(r => r.UpdatePasswordHashAsync(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task ChangePassword_WithCorrectCurrentPassword_UpdatesHashAndReturnsNewToken()
    {
        var hash = BCrypt.Net.BCrypt.HashPassword("current-password");

        var user = new User
        {
            Id = "1",
            Name = "X",
            Email = "user@example.com",
            PasswordHash = hash,
            TokenVersion = 0
        };

        User? updatedUser = null;
        string? savedPasswordHash = null;

        _usersMock.Setup(r => r.GetByIdAsync("1"))
            .ReturnsAsync(user);

        _usersMock.Setup(r => r.UpdatePasswordHashAsync(
                "1",
                It.IsAny<string>()))
            .Returns((string userId, string newPasswordHash) =>
            {
                savedPasswordHash = newPasswordHash;

                updatedUser = new User
                {
                    Id = user.Id,
                    Name = user.Name,
                    Email = user.Email,
                    PasswordHash = newPasswordHash,
                    EmailConfirmed = true,
                    TokenVersion = user.TokenVersion + 1
                };

                return Task.FromResult<User?>(updatedUser);
            });

        _jwtMock.Setup(j => j.GenerateToken(It.IsAny<User>()))
            .Returns("new-jwt-token");

        var controller = CreateController(authenticatedUserId: "1");

        var result = await controller.ChangePassword(
            new ChangePasswordRequest(
                CurrentPassword: "current-password",
                NewPassword: "brand-new-password"));

        var okResult = result.Should()
            .BeOfType<OkObjectResult>()
            .Subject;

        var response = okResult.Value.Should()
            .BeOfType<AuthResponse>()
            .Subject;

        response.Token.Should().Be("new-jwt-token");

        savedPasswordHash.Should().NotBeNullOrWhiteSpace();

        BCrypt.Net.BCrypt.Verify(
            "brand-new-password",
            savedPasswordHash!).Should().BeTrue();

        updatedUser.Should().NotBeNull();
        updatedUser!.TokenVersion.Should().Be(1);

        _usersMock.Verify(
            r => r.UpdatePasswordHashAsync("1", It.IsAny<string>()),
            Times.Once);

        _jwtMock.Verify(
            j => j.GenerateToken(It.Is<User>(
                u => u.Id == "1" && u.TokenVersion == 1)),
            Times.Once);
    }

    // ---------- Forgot / reset password ----------

    private static User ConfirmedUser(string? resetToken = null, DateTime? resetExpiresAt = null) => new()
    {
        Id = "1",
        Name = "Test User",
        Email = "user@example.com",
        PasswordHash = "h",
        EmailConfirmed = true,
        PasswordResetTokenHash = resetToken == null ? null : PasswordResetToken.Hash(resetToken),
        PasswordResetExpiresAt = resetExpiresAt
    };

    [Fact]
    public async Task ForgotPassword_WithBlankEmail_ReturnsBadRequest()
    {
        var controller = CreateController();

        var result = await controller.ForgotPassword(new ForgotPasswordRequest(Email: "  "));

        result.Should().BeOfType<BadRequestObjectResult>();
    }

    [Fact]
    public async Task ForgotPassword_WithUnknownEmail_ReturnsOkAndSendsNothing()
    {
        _usersMock.Setup(r => r.GetByEmailAsync("nobody@example.com")).ReturnsAsync((User?)null);
        var controller = CreateController();

        var result = await controller.ForgotPassword(new ForgotPasswordRequest(Email: "nobody@example.com"));

        result.Should().BeOfType<OkObjectResult>();
        _usersMock.Verify(r => r.SetPasswordResetTokenAsync(
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<DateTime>()), Times.Never);
        _emailMock.Verify(e => e.SendPasswordResetEmailAsync(
            It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task ForgotPassword_WithUnconfirmedUser_ReturnsOkAndSendsNothing()
    {
        var user = ConfirmedUser();
        user.EmailConfirmed = false;
        _usersMock.Setup(r => r.GetByEmailAsync("user@example.com")).ReturnsAsync(user);
        var controller = CreateController();

        var result = await controller.ForgotPassword(new ForgotPasswordRequest(Email: "user@example.com"));

        result.Should().BeOfType<OkObjectResult>();
        _emailMock.Verify(e => e.SendPasswordResetEmailAsync(
            It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task ForgotPassword_WithConfirmedUser_StoresOnlyTheHashAndEmailsTheRawToken()
    {
        _usersMock.Setup(r => r.GetByEmailAsync("user@example.com")).ReturnsAsync(ConfirmedUser());

        string? storedHash = null;
        DateTime? storedExpiry = null;
        string? sentLink = null;

        _usersMock.Setup(r => r.SetPasswordResetTokenAsync("1", It.IsAny<string>(), It.IsAny<DateTime>()))
            .Callback<string, string, DateTime>((_, hash, expires) =>
            {
                storedHash = hash;
                storedExpiry = expires;
            })
            .Returns(Task.CompletedTask);
        _emailMock.Setup(e => e.SendPasswordResetEmailAsync("user@example.com", It.IsAny<string>()))
            .Callback<string, string>((_, link) => sentLink = link)
            .Returns(Task.CompletedTask);

        var controller = CreateController();
        controller.Request.Scheme = "https";
        controller.Request.Host = new HostString("api.example.com");

        var result = await controller.ForgotPassword(new ForgotPasswordRequest(Email: "user@example.com"));

        result.Should().BeOfType<OkObjectResult>();
        sentLink.Should().NotBeNull();

        var token = System.Web.HttpUtility.ParseQueryString(new Uri(sentLink!).Query)["token"];
        token.Should().NotBeNullOrWhiteSpace();
        storedHash.Should().NotBe(token, "the raw token must never be stored");
        storedHash.Should().Be(PasswordResetToken.Hash(token!));
        storedExpiry!.Value.Should().BeCloseTo(DateTime.UtcNow.AddMinutes(30), TimeSpan.FromMinutes(1));
    }

    [Fact]
    public async Task ForgotPassword_WhenAResetWasJustIssued_DoesNotSendAnotherEmail()
    {
        // Expiry 30 minutes from now means the previous token was issued just now.
        var user = ConfirmedUser("old-token", DateTime.UtcNow.AddMinutes(30));
        _usersMock.Setup(r => r.GetByEmailAsync("user@example.com")).ReturnsAsync(user);
        var controller = CreateController();

        var result = await controller.ForgotPassword(new ForgotPasswordRequest(Email: "user@example.com"));

        result.Should().BeOfType<OkObjectResult>();
        _emailMock.Verify(e => e.SendPasswordResetEmailAsync(
            It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task ForgotPassword_WhenThePreviousResetIsOlderThanTheCooldown_SendsANewEmail()
    {
        // Expiry 10 minutes from now means the previous token was issued 20 minutes ago.
        var user = ConfirmedUser("old-token", DateTime.UtcNow.AddMinutes(10));
        _usersMock.Setup(r => r.GetByEmailAsync("user@example.com")).ReturnsAsync(user);
        var controller = CreateController();

        await controller.ForgotPassword(new ForgotPasswordRequest(Email: "user@example.com"));

        _emailMock.Verify(e => e.SendPasswordResetEmailAsync("user@example.com", It.IsAny<string>()), Times.Once);
    }

    [Fact]
    public async Task ForgotPassword_WhenEmailSendThrows_StillReturnsOk()
    {
        _usersMock.Setup(r => r.GetByEmailAsync("user@example.com")).ReturnsAsync(ConfirmedUser());
        _emailMock.Setup(e => e.SendPasswordResetEmailAsync(It.IsAny<string>(), It.IsAny<string>()))
            .ThrowsAsync(new Exception("Provider down"));
        var controller = CreateController();

        var result = await controller.ForgotPassword(new ForgotPasswordRequest(Email: "user@example.com"));

        result.Should().BeOfType<OkObjectResult>();
    }

    [Fact]
    public async Task ResetPassword_WithTooShortPassword_ReturnsBadRequest()
    {
        var controller = CreateController();

        var result = await controller.ResetPassword(
            new ResetPasswordRequest(Email: "user@example.com", Token: "token", NewPassword: "short"));

        result.Should().BeOfType<BadRequestObjectResult>();
        _usersMock.Verify(r => r.ResetPasswordAsync(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task ResetPassword_WithUnknownEmail_ReturnsBadRequest()
    {
        _usersMock.Setup(r => r.GetByEmailAsync("nobody@example.com")).ReturnsAsync((User?)null);
        var controller = CreateController();

        var result = await controller.ResetPassword(
            new ResetPasswordRequest(Email: "nobody@example.com", Token: "token", NewPassword: "new-password-123"));

        result.Should().BeOfType<BadRequestObjectResult>();
    }

    [Fact]
    public async Task ResetPassword_WhenNoResetWasRequested_ReturnsBadRequest()
    {
        _usersMock.Setup(r => r.GetByEmailAsync("user@example.com")).ReturnsAsync(ConfirmedUser());
        var controller = CreateController();

        var result = await controller.ResetPassword(
            new ResetPasswordRequest(Email: "user@example.com", Token: "token", NewPassword: "new-password-123"));

        result.Should().BeOfType<BadRequestObjectResult>();
        _usersMock.Verify(r => r.ResetPasswordAsync(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task ResetPassword_WithWrongToken_ReturnsBadRequestAndDoesNotReset()
    {
        var user = ConfirmedUser("valid-token", DateTime.UtcNow.AddMinutes(10));
        _usersMock.Setup(r => r.GetByEmailAsync("user@example.com")).ReturnsAsync(user);
        var controller = CreateController();

        var result = await controller.ResetPassword(
            new ResetPasswordRequest(Email: "user@example.com", Token: "other-token", NewPassword: "new-password-123"));

        result.Should().BeOfType<BadRequestObjectResult>();
        _usersMock.Verify(r => r.ResetPasswordAsync(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task ResetPassword_WithExpiredToken_ReturnsBadRequestAndDoesNotReset()
    {
        var user = ConfirmedUser("valid-token", DateTime.UtcNow.AddMinutes(-1));
        _usersMock.Setup(r => r.GetByEmailAsync("user@example.com")).ReturnsAsync(user);
        var controller = CreateController();

        var result = await controller.ResetPassword(
            new ResetPasswordRequest(Email: "user@example.com", Token: "valid-token", NewPassword: "new-password-123"));

        result.Should().BeOfType<BadRequestObjectResult>();
        _usersMock.Verify(r => r.ResetPasswordAsync(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task ResetPassword_WithValidToken_SavesAHashedPasswordAndReturnsNoContent()
    {
        var user = ConfirmedUser("valid-token", DateTime.UtcNow.AddMinutes(10));
        _usersMock.Setup(r => r.GetByEmailAsync("user@example.com")).ReturnsAsync(user);

        string? savedHash = null;
        _usersMock.Setup(r => r.ResetPasswordAsync("1", It.IsAny<string>()))
            .Callback<string, string>((_, hash) => savedHash = hash)
            .Returns(Task.CompletedTask);
        var controller = CreateController();

        var result = await controller.ResetPassword(
            new ResetPasswordRequest(Email: "user@example.com", Token: "valid-token", NewPassword: "new-password-123"));

        result.Should().BeOfType<NoContentResult>();
        savedHash.Should().NotBeNull();
        savedHash.Should().NotBe("new-password-123", "the password must be stored hashed");
        BCrypt.Net.BCrypt.Verify("new-password-123", savedHash).Should().BeTrue();
    }

    [Fact]
    public async Task Register_StoresHashedConfirmationTokenAndExpiry()
    {
        _usersMock.Setup(r => r.GetByEmailAsync("new@example.com"))
            .ReturnsAsync((User?)null);

        User? savedUser = null;
        string? sentLink = null;

        _usersMock.Setup(r => r.CreateAsync(It.IsAny<User>()))
            .Callback<User>(u => savedUser = u)
            .Returns(Task.CompletedTask);

        _emailMock.Setup(e => e.SendConfirmationEmailAsync(
                "new@example.com",
                It.IsAny<string>()))
            .Callback<string, string>((_, link) => sentLink = link)
            .Returns(Task.CompletedTask);

        var controller = CreateController();
        controller.Request.Scheme = "https";
        controller.Request.Host = new HostString("api.example.com");

        var before = DateTime.UtcNow;

        var result = await controller.Register(
            new RegisterRequest(
                Name: "Test User",
                Email: "new@example.com",
                Password: "password123"));

        result.Should().BeOfType<OkObjectResult>();
        savedUser.Should().NotBeNull();
        sentLink.Should().NotBeNull();

        var token = System.Web.HttpUtility.ParseQueryString(
            new Uri(sentLink!).Query)["token"];

        token.Should().NotBeNullOrWhiteSpace();

        savedUser!.EmailConfirmationTokenHash.Should()
            .Be(PasswordResetToken.Hash(token!));

        savedUser.EmailConfirmationTokenHash.Should().NotBe(token);

        savedUser.EmailConfirmationTokenExpiresAt.Should()
            .BeCloseTo(
                before.AddMinutes(30),
                TimeSpan.FromMinutes(1));

        savedUser.EmailConfirmationLastSentAt.Should()
            .BeCloseTo(before, TimeSpan.FromMinutes(1));
    }

    [Fact]
    public async Task ConfirmEmail_WithValidToken_ConfirmsAndReturnsJwt()
    {
        const string rawToken = "valid-confirmation-token";

        var user = new User
        {
            Id = "1",
            Name = "Test User",
            Email = "user@example.com",
            PasswordHash = "hash",
            EmailConfirmed = true
        };

        _usersMock.Setup(r => r.ConfirmEmailAsync(
                "1",
                PasswordResetToken.Hash(rawToken),
                It.IsAny<DateTime>()))
            .ReturnsAsync(user);

        _jwtMock.Setup(j => j.GenerateToken(user))
            .Returns("confirmed-jwt");

        var controller = CreateController();

        var result = await controller.ConfirmEmail("1", rawToken);

        var content = result.Should()
            .BeOfType<ContentResult>()
            .Subject;

        content.Content.Should().Contain("Email confirmed!");
        content.Content.Should().Contain("confirmed-jwt");

        _jwtMock.Verify(
            j => j.GenerateToken(user),
            Times.Once);
    }

    [Fact]
    public async Task ConfirmEmail_WithInvalidToken_ReturnsFailure()
    {
        _usersMock.Setup(r => r.ConfirmEmailAsync(
                "1",
                It.IsAny<string>(),
                It.IsAny<DateTime>()))
            .ReturnsAsync((User?)null);

        var controller = CreateController();

        var result = await controller.ConfirmEmail(
            "1",
            "invalid-token");

        var content = result.Should()
            .BeOfType<ContentResult>()
            .Subject;

        content.Content.Should().Contain("Link invalid or expired");

        _jwtMock.Verify(
            j => j.GenerateToken(It.IsAny<User>()),
            Times.Never);
    }

    [Fact]
    public async Task ResendConfirmation_WithUnconfirmedUser_SendsNewHashedToken()
    {
        var user = new User
        {
            Id = "1",
            Name = "Test User",
            Email = "user@example.com",
            PasswordHash = "hash",
            EmailConfirmed = false
        };

        _usersMock.Setup(r => r.GetByEmailAsync("user@example.com"))
            .ReturnsAsync(user);

        string? storedHash = null;
        DateTime? storedExpiry = null;
        DateTime? sentAt = null;
        DateTime? cooldownCutoff = null;
        string? sentLink = null;

        _usersMock.Setup(r => r.TrySetEmailConfirmationTokenAsync(
                "1",
                It.IsAny<string>(),
                It.IsAny<DateTime>(),
                It.IsAny<DateTime>(),
                It.IsAny<DateTime>()))
            .Callback<string, string, DateTime, DateTime, DateTime>(
                (_, hash, expiry, sent, cutoff) =>
                {
                    storedHash = hash;
                    storedExpiry = expiry;
                    sentAt = sent;
                    cooldownCutoff = cutoff;
                })
            .ReturnsAsync(true);

        _emailMock.Setup(e => e.SendConfirmationEmailAsync(
                "user@example.com",
                It.IsAny<string>()))
            .Callback<string, string>((_, link) => sentLink = link)
            .Returns(Task.CompletedTask);

        var controller = CreateController();
        controller.Request.Scheme = "https";
        controller.Request.Host = new HostString("api.example.com");

        var before = DateTime.UtcNow;

        var result = await controller.ResendConfirmationEmail(
            new ResendEmailConfirmationRequest("user@example.com"));

        result.Should().BeOfType<OkObjectResult>();

        sentLink.Should().NotBeNull();

        var rawToken = System.Web.HttpUtility.ParseQueryString(
            new Uri(sentLink!).Query)["token"];

        rawToken.Should().NotBeNullOrWhiteSpace();
        storedHash.Should().Be(PasswordResetToken.Hash(rawToken!));
        storedHash.Should().NotBe(rawToken);

        storedExpiry.Should().BeCloseTo(
            before.AddMinutes(30),
            TimeSpan.FromMinutes(1));

        sentAt.Should().BeCloseTo(before, TimeSpan.FromMinutes(1));

        cooldownCutoff.Should().BeCloseTo(
            sentAt!.Value.AddMinutes(-1),
            TimeSpan.FromSeconds(2));
    }

    [Fact]
    public async Task ResendConfirmation_WithUnknownEmail_ReturnsGenericResponse()
    {
        _usersMock.Setup(r => r.GetByEmailAsync("unknown@example.com"))
            .ReturnsAsync((User?)null);

        var controller = CreateController();

        var result = await controller.ResendConfirmationEmail(
            new ResendEmailConfirmationRequest("unknown@example.com"));

        result.Should().BeOfType<OkObjectResult>();

        _usersMock.Verify(
            r => r.TrySetEmailConfirmationTokenAsync(
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<DateTime>(),
                It.IsAny<DateTime>(),
                It.IsAny<DateTime>()),
            Times.Never);

        _emailMock.Verify(
            e => e.SendConfirmationEmailAsync(
                It.IsAny<string>(),
                It.IsAny<string>()),
            Times.Never);
    }

    [Fact]
    public async Task ResendConfirmation_DuringCooldown_DoesNotSendEmail()
    {
        var user = new User
        {
            Id = "1",
            Name = "Test User",
            Email = "user@example.com",
            PasswordHash = "hash",
            EmailConfirmed = false
        };

        _usersMock.Setup(r => r.GetByEmailAsync("user@example.com"))
            .ReturnsAsync(user);

        _usersMock.Setup(r => r.TrySetEmailConfirmationTokenAsync(
                "1",
                It.IsAny<string>(),
                It.IsAny<DateTime>(),
                It.IsAny<DateTime>(),
                It.IsAny<DateTime>()))
            .ReturnsAsync(false);

        var controller = CreateController();

        var result = await controller.ResendConfirmationEmail(
            new ResendEmailConfirmationRequest("user@example.com"));

        result.Should().BeOfType<OkObjectResult>();

        _emailMock.Verify(
            e => e.SendConfirmationEmailAsync(
                It.IsAny<string>(),
                It.IsAny<string>()),
            Times.Never);
    }
}