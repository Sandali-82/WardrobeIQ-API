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

public class ClothingItemControllerUnitTests
{
    private readonly Mock<IClothingItemRepository> _itemsMock = new();
    private const string TestUserId = "user-1";

    private ClothingItemController CreateController()
    {
        var controller = new ClothingItemController(_itemsMock.Object);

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
    public async Task GetAll_ReturnsItemsFromRepositoryForCurrentUser()
    {
        _itemsMock.Setup(r => r.GetAllForUserAsync(TestUserId, null, null))
            .ReturnsAsync(new List<ClothingItem>
            {
                new() { Id = "1", UserId = TestUserId, Name = "Shirt", ImageUrl = "x", Category = "top", Color = "blue" }
            });
        var controller = CreateController();

        var result = await controller.GetAll(category: null, color: null);

        var ok = result.Result.Should().BeOfType<OkObjectResult>().Subject;
        var items = ok.Value.Should().BeAssignableTo<IEnumerable<ClothingItemResponse>>().Subject;
        items.Should().ContainSingle(i => i.Name == "Shirt");
    }

    [Fact]
    public async Task GetById_WhenNotFound_ReturnsNotFound()
    {
        _itemsMock.Setup(r => r.GetByIdAsync("missing-id", TestUserId)).ReturnsAsync((ClothingItem?)null);
        var controller = CreateController();

        var result = await controller.GetById("missing-id");

        result.Result.Should().BeOfType<NotFoundResult>();
    }

    [Fact]
    public async Task Create_LowercasesColorBeforeSaving()
    {
        var controller = CreateController();
        var request = new CreateClothingItemRequest("Jacket", "https://x.com/j.jpg", "outerwear", "Black", "winter", null);

        await controller.Create(request);

        _itemsMock.Verify(r => r.CreateAsync(It.Is<ClothingItem>(
            i => i.Color == "black" && i.UserId == TestUserId)), Times.Once);
    }

    [Fact]
    public async Task Create_WithNoSeasonProvided_DefaultsToAllSeason()
    {
        var controller = CreateController();
        var request = new CreateClothingItemRequest("Jacket", "https://x.com/j.jpg", "outerwear", "black", null, null);

        await controller.Create(request);

        _itemsMock.Verify(r => r.CreateAsync(It.Is<ClothingItem>(
            i => i.Season == "all-season")), Times.Once);
    }

    [Fact]
    public async Task Update_WhenRepositoryReportsNoMatch_ReturnsNotFound()
    {
        _itemsMock.Setup(r => r.UpdateAsync(
            "missing-id", TestUserId, It.IsAny<ClothingItem>())).ReturnsAsync(false);
        var controller = CreateController();
        var request = new CreateClothingItemRequest("X", "https://x.com/x.jpg", "top", "red", "summer", null);

        var result = await controller.Update("missing-id", request);

        result.Should().BeOfType<NotFoundResult>();
    }

    [Fact]
    public async Task Update_WhenRepositoryReportsMatch_ReturnsNoContent()
    {
        _itemsMock.Setup(r => r.UpdateAsync(
            "item-1", TestUserId, It.IsAny<ClothingItem>())).ReturnsAsync(true);
        var controller = CreateController();
        var request = new CreateClothingItemRequest("X", "https://x.com/x.jpg", "top", "red", "summer", null);

        var result = await controller.Update("item-1", request);

        result.Should().BeOfType<NoContentResult>();
    }

    [Fact]
    public async Task Delete_WhenRepositoryReportsDeleted_ReturnsNoContent()
    {
        _itemsMock.Setup(r => r.DeleteAsync("item-1", TestUserId)).ReturnsAsync(true);
        var controller = CreateController();

        var result = await controller.Delete("item-1");

        result.Should().BeOfType<NoContentResult>();
    }

    [Fact]
    public async Task Delete_WhenRepositoryReportsNothingDeleted_ReturnsNotFound()
    {
        _itemsMock.Setup(r => r.DeleteAsync("missing-id", TestUserId)).ReturnsAsync(false);
        var controller = CreateController();

        var result = await controller.Delete("missing-id");

        result.Should().BeOfType<NotFoundResult>();
    }
}
