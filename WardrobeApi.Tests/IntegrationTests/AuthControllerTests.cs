using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using System.Security.Claims;
using WardrobeApi.Controllers;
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
        var controller = new AuthController(_usersMock.Object, _jwtMock.Object, _emailMock.Object);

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
    public async Task ChangePassword_WithCorrectCurrentPassword_UpdatesHashAndReturnsNoContent()
    {
        var hash = BCrypt.Net.BCrypt.HashPassword("current-password");
        var user = new User { Id = "1", Name = "X", Email = "user@example.com", PasswordHash = hash };
        _usersMock.Setup(r => r.GetByIdAsync("1")).ReturnsAsync(user);
        var controller = CreateController(authenticatedUserId: "1");

        var result = await controller.ChangePassword(
            new ChangePasswordRequest(CurrentPassword: "current-password", NewPassword: "brand-new-password"));

        result.Should().BeOfType<NoContentResult>();
        _usersMock.Verify(r => r.UpdatePasswordHashAsync("1", It.IsAny<string>()), Times.Once);
    }
}