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

// Fills the gaps in OutfitControllerUnitTests: GetById success and the
// successful Update path.
public class OutfitControllerExtraUnitTests
{
    private readonly Mock<IOutfitRepository> _outfitsMock = new();
    private const string TestUserId = "user-1";

    private OutfitController CreateController()
    {
        var controller = new OutfitController(_outfitsMock.Object);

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
    public async Task GetById_WhenFound_ReturnsOk()
    {
        _outfitsMock.Setup(r => r.GetByIdAsync("outfit-1", TestUserId)).ReturnsAsync(
            new Outfit { Id = "outfit-1", UserId = TestUserId, Name = "Casual", ItemIds = new List<string> { "item-1" } });
        var controller = CreateController();

        var result = await controller.GetById("outfit-1");

        result.Result.Should().BeOfType<OkObjectResult>();
    }

    [Fact]
    public async Task Update_WhenItemsOwnedAndOutfitMatches_ReturnsNoContent()
    {
        var itemIds = new List<string> { "item-1", "item-2" };
        _outfitsMock.Setup(r => r.CountOwnedItemsAsync(TestUserId, itemIds)).ReturnsAsync(2);
        _outfitsMock.Setup(r => r.UpdateAsync("outfit-1", TestUserId, "Renamed", itemIds)).ReturnsAsync(true);
        var controller = CreateController();
        var request = new CreateOutfitRequest(Name: "Renamed", ItemIds: itemIds);

        var result = await controller.Update("outfit-1", request);

        result.Should().BeOfType<NoContentResult>();
        _outfitsMock.Verify(r => r.UpdateAsync("outfit-1", TestUserId, "Renamed", itemIds), Times.Once);
    }
}
