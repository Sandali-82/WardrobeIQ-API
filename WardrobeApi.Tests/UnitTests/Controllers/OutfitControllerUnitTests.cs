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

public class OutfitControllerUnitTests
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
    public async Task Create_WithEmptyItemIds_ReturnsBadRequestWithoutTouchingRepository()
    {
        var controller = CreateController();
        var request = new CreateOutfitRequest(Name: "Empty Outfit", ItemIds: new List<string>());

        var result = await controller.Create(request);

        result.Result.Should().BeOfType<BadRequestObjectResult>();
        _outfitsMock.Verify(r => r.CreateAsync(It.IsAny<Outfit>()), Times.Never);
    }

    [Fact]
    public async Task Create_WhenNotAllItemsAreOwned_ReturnsBadRequest()
    {
        var itemIds = new List<string> { "item-1", "item-2" };
        _outfitsMock.Setup(r => r.CountOwnedItemsAsync(TestUserId, itemIds)).ReturnsAsync(1); // only 1 of 2 owned
        var controller = CreateController();
        var request = new CreateOutfitRequest(Name: "Outfit", ItemIds: itemIds);

        var result = await controller.Create(request);

        result.Result.Should().BeOfType<BadRequestObjectResult>();
        _outfitsMock.Verify(r => r.CreateAsync(It.IsAny<Outfit>()), Times.Never);
    }

    [Fact]
    public async Task Create_WhenAllItemsAreOwned_CreatesOutfitForCurrentUser()
    {
        var itemIds = new List<string> { "item-1", "item-2" };
        _outfitsMock.Setup(r => r.CountOwnedItemsAsync(TestUserId, itemIds)).ReturnsAsync(2);
        var controller = CreateController();
        var request = new CreateOutfitRequest(Name: "Weekend Look", ItemIds: itemIds);

        var result = await controller.Create(request);

        result.Result.Should().BeOfType<CreatedAtActionResult>();
        _outfitsMock.Verify(r => r.CreateAsync(It.Is<Outfit>(
            o => o.UserId == TestUserId && o.Name == "Weekend Look")), Times.Once);
    }

    [Fact]
    public async Task GetById_WhenNotFound_ReturnsNotFound()
    {
        _outfitsMock.Setup(r => r.GetByIdAsync("missing-id", TestUserId)).ReturnsAsync((Outfit?)null);
        var controller = CreateController();

        var result = await controller.GetById("missing-id");

        result.Result.Should().BeOfType<NotFoundResult>();
    }

    [Fact]
    public async Task Update_WhenItemsNotOwned_ReturnsBadRequestWithoutCallingUpdate()
    {
        var itemIds = new List<string> { "item-1" };
        _outfitsMock.Setup(r => r.CountOwnedItemsAsync(TestUserId, itemIds)).ReturnsAsync(0);
        var controller = CreateController();
        var request = new CreateOutfitRequest(Name: "X", ItemIds: itemIds);

        var result = await controller.Update("outfit-1", request);

        result.Should().BeOfType<BadRequestObjectResult>();
        _outfitsMock.Verify(r => r.UpdateAsync(
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<List<string>>()), Times.Never);
    }

    [Fact]
    public async Task Update_WhenRepositoryReportsNoMatch_ReturnsNotFound()
    {
        var itemIds = new List<string> { "item-1" };
        _outfitsMock.Setup(r => r.CountOwnedItemsAsync(TestUserId, itemIds)).ReturnsAsync(1);
        _outfitsMock.Setup(r => r.UpdateAsync("missing-id", TestUserId, "X", itemIds)).ReturnsAsync(false);
        var controller = CreateController();
        var request = new CreateOutfitRequest(Name: "X", ItemIds: itemIds);

        var result = await controller.Update("missing-id", request);

        result.Should().BeOfType<NotFoundResult>();
    }

    [Fact]
    public async Task Delete_WhenRepositoryReportsDeleted_ReturnsNoContent()
    {
        _outfitsMock.Setup(r => r.DeleteAsync("outfit-1", TestUserId)).ReturnsAsync(true);
        var controller = CreateController();

        var result = await controller.Delete("outfit-1");

        result.Should().BeOfType<NoContentResult>();
    }

    [Fact]
    public async Task Delete_WhenRepositoryReportsNothingDeleted_ReturnsNotFound()
    {
        _outfitsMock.Setup(r => r.DeleteAsync("missing-id", TestUserId)).ReturnsAsync(false);
        var controller = CreateController();

        var result = await controller.Delete("missing-id");

        result.Should().BeOfType<NotFoundResult>();
    }
}
