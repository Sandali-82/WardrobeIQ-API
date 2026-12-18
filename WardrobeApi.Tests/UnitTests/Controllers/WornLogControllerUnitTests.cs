using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using System.Security.Claims;
using WardrobeApi.Controllers;
using WardrobeApi.DTOs;
using WardrobeApi.Models;
using WardrobeApi.Repositories;

namespace WardrobeApi.Tests.UnitTests.Controllers;

public class WornLogControllerUnitTests
{
    private readonly Mock<IWornLogRepository> _wornLogsMock = new();
    private const string TestUserId = "user-1";

    private WornLogController CreateController()
    {
        var controller = new WornLogController(_wornLogsMock.Object);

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

    [Fact]
    public async Task Create_WithOutfitNotOwnedByUser_ReturnsBadRequest()
    {
        _wornLogsMock.Setup(r => r.GetOwnedOutfitAsync("outfit-1", TestUserId)).ReturnsAsync((Outfit?)null);
        var controller = CreateController();
        var request = new CreateWornLogRequest(OutfitId: "outfit-1", DateWorn: DateTime.UtcNow);

        var result = await controller.Create(request);

        result.Result.Should().BeOfType<BadRequestObjectResult>();
        _wornLogsMock.Verify(r => r.CreateAsync(It.IsAny<WornLog>()), Times.Never);
    }

    [Fact]
    public async Task Create_WhenNoExistingLogForThatDate_CreatesNewLog()
    {
        var outfit = new Outfit { Id = "outfit-1", UserId = TestUserId, Name = "Casual", ItemIds = new() };
        var date = new DateTime(2026, 6, 15);
        _wornLogsMock.Setup(r => r.GetOwnedOutfitAsync("outfit-1", TestUserId)).ReturnsAsync(outfit);
        _wornLogsMock.Setup(r => r.GetByUserAndDateAsync(TestUserId, date)).ReturnsAsync((WornLog?)null);
        _wornLogsMock.Setup(r => r.CreateAsync(It.IsAny<WornLog>()))
            .ReturnsAsync((WornLog log) => { log.Id = "new-log-id"; return log; });
        var controller = CreateController();
        var request = new CreateWornLogRequest(OutfitId: "outfit-1", DateWorn: date);

        var result = await controller.Create(request);

        var ok = result.Result.Should().BeOfType<OkObjectResult>().Subject;
        var response = ok.Value.Should().BeOfType<WornLogResponse>().Subject;
        response.OutfitName.Should().Be("Casual");
        _wornLogsMock.Verify(r => r.CreateAsync(It.Is<WornLog>(
            w => w.UserId == TestUserId && w.OutfitId == "outfit-1" && w.DateWorn == date)), Times.Once);
        _wornLogsMock.Verify(r => r.UpdateOutfitForExistingLogAsync(
        It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task Create_WhenLogAlreadyExistsForThatDate_OverwritesInsteadOfCreating()
    {
        var outfit = new Outfit { Id = "outfit-2", UserId = TestUserId, Name = "Formal", ItemIds = new() };
        var date = new DateTime(2026, 6, 15);
        var existingLog = new WornLog { Id = "existing-log-id", UserId = TestUserId, OutfitId = "outfit-1", DateWorn = date };
        _wornLogsMock.Setup(r => r.GetOwnedOutfitAsync("outfit-2", TestUserId)).ReturnsAsync(outfit);
        _wornLogsMock.Setup(r => r.GetByUserAndDateAsync(TestUserId, date)).ReturnsAsync(existingLog);
        var controller = CreateController();
        var request = new CreateWornLogRequest(OutfitId: "outfit-2", DateWorn: date);

        var result = await controller.Create(request);

        result.Result.Should().BeOfType<OkObjectResult>();
        _wornLogsMock.Verify(r => r.UpdateOutfitForExistingLogAsync("existing-log-id", TestUserId, "outfit-2"), Times.Once);
        _wornLogsMock.Verify(r => r.CreateAsync(It.IsAny<WornLog>()), Times.Never);
    }

    [Fact]
    public async Task GetRange_WhenOutfitNoLongerExists_UsesDeletedOutfitPlaceholder()
    {
        var date = new DateTime(2026, 6, 15);
        _wornLogsMock.Setup(r => r.GetRangeForUserAsync(TestUserId, null, null)).ReturnsAsync(new List<WornLog>
        {
            new() { Id = "log-1", UserId = TestUserId, OutfitId = "gone-outfit", DateWorn = date }
        });
        // Empty dictionary - simulates the outfit id not being found.
        _wornLogsMock.Setup(r => r.GetOutfitNamesByIdAsync(It.IsAny<List<string>>(), TestUserId))
            .ReturnsAsync(new Dictionary<string, string>());
        var controller = CreateController();

        var result = await controller.GetRange(from: null, to: null);

        var ok = result.Result.Should().BeOfType<OkObjectResult>().Subject;
        var logs = ok.Value.Should().BeAssignableTo<IEnumerable<WornLogResponse>>().Subject;
        logs.Should().ContainSingle(l => l.OutfitName == "(deleted outfit)");
    }

    [Fact]
    public async Task GetRange_WithNoLogs_ReturnsEmptyListWithoutQueryingOutfitNames()
    {
        _wornLogsMock.Setup(r => r.GetRangeForUserAsync(TestUserId, null, null)).ReturnsAsync(new List<WornLog>());
        var controller = CreateController();

        var result = await controller.GetRange(from: null, to: null);

        var ok = result.Result.Should().BeOfType<OkObjectResult>().Subject;
        var logs = ok.Value.Should().BeAssignableTo<IEnumerable<WornLogResponse>>().Subject;
        logs.Should().BeEmpty();
        _wornLogsMock.Verify(r => r.GetOutfitNamesByIdAsync(It.IsAny<List<string>>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task Delete_WhenRepositoryReportsDeleted_ReturnsNoContent()
    {
        _wornLogsMock.Setup(r => r.DeleteAsync("log-1", TestUserId)).ReturnsAsync(true);
        var controller = CreateController();

        var result = await controller.Delete("log-1");

        result.Should().BeOfType<NoContentResult>();
    }

    [Fact]
    public async Task Delete_WhenRepositoryReportsNothingDeleted_ReturnsNotFound()
    {
        _wornLogsMock.Setup(r => r.DeleteAsync("missing-id", TestUserId)).ReturnsAsync(false);
        var controller = CreateController();

        var result = await controller.Delete("missing-id");

        result.Should().BeOfType<NotFoundResult>();
    }
}
