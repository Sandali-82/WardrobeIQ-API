using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using System.Security.Claims;
using WardrobeApi.Controllers;
using WardrobeApi.Models;
using WardrobeApi.Repositories;
using WardrobeApi.Services;

namespace WardrobeApi.Tests.UnitTests.Controllers;

// Fills the gaps in ProfileControllerUnitTests: the GET endpoints for body
// shape and undertone, plus the face-shape "found" case.
public class ProfileControllerGetterUnitTests
{
    private readonly Mock<IUserRepository> _usersMock = new();
    private readonly Mock<IGeminiService> _geminiMock = new();
    private const string TestUserId = "user-1";

    private ProfileController CreateController()
    {
        var controller = new ProfileController(
    _usersMock.Object, _geminiMock.Object, NullLogger<ProfileController>.Instance);

        var identity = new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.NameIdentifier, TestUserId)
        }, "TestAuth");

        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) }
        };
        return controller;
    }

    private static User PlainUser() =>
        new() { Id = TestUserId, Name = "X", Email = "x@x.com", PasswordHash = "h" };

    // ---------- Face shape ----------

    [Fact]
    public async Task GetFaceShape_WhenCalculated_ReturnsOk()
    {
        var user = PlainUser();
        user.FaceShape = "round";
        _usersMock.Setup(r => r.GetByIdAsync(TestUserId)).ReturnsAsync(user);
        var controller = CreateController();

        var result = await controller.GetFaceShape();

        result.Result.Should().BeOfType<OkObjectResult>();
    }

    // ---------- Body shape ----------

    [Fact]
    public async Task GetBodyShape_WhenNotCalculated_ReturnsNotFound()
    {
        _usersMock.Setup(r => r.GetByIdAsync(TestUserId)).ReturnsAsync(PlainUser());
        var controller = CreateController();

        var result = await controller.GetBodyShape();

        result.Result.Should().BeOfType<NotFoundObjectResult>();
    }

    [Fact]
    public async Task GetBodyShape_WhenCalculated_ReturnsOk()
    {
        var user = PlainUser();
        user.BodyShape = "hourglass";
        _usersMock.Setup(r => r.GetByIdAsync(TestUserId)).ReturnsAsync(user);
        var controller = CreateController();

        var result = await controller.GetBodyShape();

        result.Result.Should().BeOfType<OkObjectResult>();
    }

    // ---------- Undertone ----------

    [Fact]
    public async Task GetUndertone_WhenNotAnalyzed_ReturnsNotFound()
    {
        _usersMock.Setup(r => r.GetByIdAsync(TestUserId)).ReturnsAsync(PlainUser());
        var controller = CreateController();

        var result = await controller.GetUndertone();

        result.Result.Should().BeOfType<NotFoundObjectResult>();
    }

    [Fact]
    public async Task GetUndertone_WhenAnalyzed_ReturnsOk()
    {
        var user = PlainUser();
        user.SkinUndertone = "warm";
        _usersMock.Setup(r => r.GetByIdAsync(TestUserId)).ReturnsAsync(user);
        var controller = CreateController();

        var result = await controller.GetUndertone();

        result.Result.Should().BeOfType<OkObjectResult>();
    }
}
