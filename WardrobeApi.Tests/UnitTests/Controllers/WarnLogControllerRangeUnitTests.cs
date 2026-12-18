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

// Fills the gaps in WornLogControllerUnitTests: GetRange with real from/to
// values, and the happy path where the outfit name is resolved.
public class WornLogControllerRangeUnitTests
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
    public async Task GetRange_WithFromAndTo_PassesBothDatesToRepository()
    {
        var from = new DateTime(2026, 6, 1);
        var to = new DateTime(2026, 6, 30);
        _wornLogsMock.Setup(r => r.GetRangeForUserAsync(TestUserId, from, to))
            .ReturnsAsync(new List<WornLog>());
        var controller = CreateController();

        var result = await controller.GetRange(from, to);

        result.Result.Should().BeOfType<OkObjectResult>();
        _wornLogsMock.Verify(r => r.GetRangeForUserAsync(TestUserId, from, to), Times.Once);
    }

    [Fact]
    public async Task GetRange_WhenOutfitStillExists_ReturnsItsName()
    {
        var date = new DateTime(2026, 6, 15);
        _wornLogsMock.Setup(r => r.GetRangeForUserAsync(TestUserId, null, null)).ReturnsAsync(new List<WornLog>
        {
            new() { Id = "log-1", UserId = TestUserId, OutfitId = "outfit-1", DateWorn = date }
        });
        _wornLogsMock.Setup(r => r.GetOutfitNamesByIdAsync(It.Is<List<string>>(ids => ids.Contains("outfit-1")), TestUserId))
    .ReturnsAsync(new Dictionary<string, string> { ["outfit-1"] = "Casual" });
        var controller = CreateController();

        var result = await controller.GetRange(from: null, to: null);

        var ok = result.Result.Should().BeOfType<OkObjectResult>().Subject;
        var logs = ok.Value.Should().BeAssignableTo<IEnumerable<WornLogResponse>>().Subject;
        logs.Should().ContainSingle(l => l.OutfitName == "Casual");
    }
}