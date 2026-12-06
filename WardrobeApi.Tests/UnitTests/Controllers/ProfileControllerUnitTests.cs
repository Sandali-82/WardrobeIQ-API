using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using System.Security.Claims;
using WardrobeApi.Controllers;
using WardrobeApi.DTOs;
using WardrobeApi.Models;
using WardrobeApi.Repositories;
using WardrobeApi.Services;

namespace WardrobeApi.Tests.UnitTests.Controllers;

public class ProfileControllerUnitTests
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

    // ---------- Face shape ----------

    [Fact]
    public async Task CalculateFaceShape_WithZeroMeasurement_ReturnsBadRequestWithoutSaving()
    {
        var controller = CreateController();
        var request = new FaceShapeRequest(ForeheadWidth: 0, CheekboneWidth: 100, JawlineWidth: 90, FaceLength: 120);

        var result = await controller.CalculateFaceShape(request);

        result.Result.Should().BeOfType<BadRequestObjectResult>();
        _usersMock.Verify(r => r.UpdateFaceShapeAsync(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task CalculateFaceShape_WithValidMeasurements_SavesShapeForCurrentUser()
    {
        var controller = CreateController();
        var request = new FaceShapeRequest(ForeheadWidth: 90, CheekboneWidth: 100, JawlineWidth: 90, FaceLength: 120);

        var result = await controller.CalculateFaceShape(request);

        result.Result.Should().BeOfType<OkObjectResult>();
        _usersMock.Verify(r => r.UpdateFaceShapeAsync(TestUserId, "round"), Times.Once);
    }

    [Fact]
    public async Task GetFaceShape_WhenNotCalculated_ReturnsNotFound()
    {
        _usersMock.Setup(r => r.GetByIdAsync(TestUserId))
            .ReturnsAsync(new User { Id = TestUserId, Name = "X", Email = "x@x.com", PasswordHash = "h" });
        var controller = CreateController();

        var result = await controller.GetFaceShape();

        result.Result.Should().BeOfType<NotFoundObjectResult>();
    }

    // ---------- Body shape ----------

    [Fact]
    public async Task CalculateBodyShape_WithNegativeMeasurement_ReturnsBadRequest()
    {
        var controller = CreateController();
        var request = new BodyShapeRequest(ShoulderWidth: 95, BustWidth: 100, WaistWidth: -5, HipWidth: 95);

        var result = await controller.CalculateBodyShape(request);

        result.Result.Should().BeOfType<BadRequestObjectResult>();
    }

    [Fact]
    public async Task CalculateBodyShape_WithValidMeasurements_SavesShapeForCurrentUser()
    {
        var controller = CreateController();
        var request = new BodyShapeRequest(ShoulderWidth: 95, BustWidth: 100, WaistWidth: 80, HipWidth: 95);

        var result = await controller.CalculateBodyShape(request);

        result.Result.Should().BeOfType<OkObjectResult>();
        _usersMock.Verify(r => r.UpdateBodyShapeAsync(TestUserId, "hourglass"), Times.Once);
    }

    // ---------- Undertone ----------

    [Fact]
    public async Task AnalyzeUndertone_WithNoImage_ReturnsBadRequestWithoutCallingGemini()
    {
        var controller = CreateController();
        var request = new UndertoneRequest(ImageBase64: "", MimeType: "image/jpeg");

        var result = await controller.AnalyzeUndertone(request);

        result.Result.Should().BeOfType<BadRequestObjectResult>();
        _geminiMock.Verify(g => g.AnalyzeSkinUndertoneAsync(
            It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task AnalyzeUndertone_WhenGeminiThrows_ReturnsBadGatewayAndDoesNotSave()
    {
        _geminiMock.Setup(g => g.AnalyzeSkinUndertoneAsync(It.IsAny<string>(), It.IsAny<string>()))
            .ThrowsAsync(new InvalidOperationException("Gemini down"));
        var controller = CreateController();
        var request = new UndertoneRequest(ImageBase64: "aGVsbG8=", MimeType: "image/jpeg");

        var result = await controller.AnalyzeUndertone(request);

        result.Result.Should().BeOfType<ObjectResult>()
            .Which.StatusCode.Should().Be(502);
        _usersMock.Verify(r => r.UpdateSkinUndertoneAsync(
            It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task AnalyzeUndertone_OnSuccess_SavesUndertoneForCurrentUser()
    {
        _geminiMock.Setup(g => g.AnalyzeSkinUndertoneAsync("aGVsbG8=", "image/jpeg"))
            .ReturnsAsync(("cool", "Cool pink tones."));
        var controller = CreateController();
        var request = new UndertoneRequest(ImageBase64: "aGVsbG8=", MimeType: "image/jpeg");

        var result = await controller.AnalyzeUndertone(request);

        result.Result.Should().BeOfType<OkObjectResult>();
        _usersMock.Verify(r => r.UpdateSkinUndertoneAsync(TestUserId, "cool"), Times.Once);
    }

    // ---------- Styling guide ----------

    [Fact]
    public async Task GetStylingGuide_WithNoFactorsCalculated_ReturnsBadRequestWithoutCallingGemini()
    {
        _usersMock.Setup(r => r.GetByIdAsync(TestUserId))
            .ReturnsAsync(new User { Id = TestUserId, Name = "X", Email = "x@x.com", PasswordHash = "h" });
        var controller = CreateController();

        var result = await controller.GetStylingGuide();

        result.Result.Should().BeOfType<BadRequestObjectResult>();
        _geminiMock.Verify(g => g.GetStylingGuideAsync(
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task GetStylingGuide_WithAFactorCalculated_ReturnsGuideFromGemini()
    {
        _usersMock.Setup(r => r.GetByIdAsync(TestUserId)).ReturnsAsync(
            new User { Id = TestUserId, Name = "X", Email = "x@x.com", PasswordHash = "h", FaceShape = "round" });
        _geminiMock.Setup(g => g.GetStylingGuideAsync("round", null, null))
            .ReturnsAsync(("necklines", "hair", "sleeves", "silhouettes", "colors", "avoid"));
        var controller = CreateController();

        var result = await controller.GetStylingGuide();

        var ok = result.Result.Should().BeOfType<OkObjectResult>().Subject;
        var guide = ok.Value.Should().BeOfType<StylingGuideResponse>().Subject;
        guide.Necklines.Should().Be("necklines");
    }
}