using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Moq;
using System.Security.Claims;
using WardrobeApi.Controllers;
using WardrobeApi.DTOs;
using WardrobeApi.Models;
using WardrobeApi.Repositories;
using WardrobeApi.Services;

namespace WardrobeApi.Tests.UnitTests.Controllers;

public class ClothingItemControllerUnitTests
{
    private readonly Mock<IClothingItemRepository> _itemsMock = new();

    private const string TestUserId = "user-1";

    private const string ValidImageUrl =
        "https://res.cloudinary.com/avb2kr31/image/upload/" +
        "wardrobe/user-1/0123456789abcdef0123456789abcdef.jpg";

    // Represents an older image URL that does not follow the new
    // user-scoped GUID format.
    private const string LegacyImageUrl =
        "https://res.cloudinary.com/avb2kr31/image/upload/" +
        "v1234567890/old-demo-image.jpg";

    private readonly CloudinaryImageUrlValidator _validator = new(
        Options.Create(new CloudinarySettings
        {
            CloudName = "avb2kr31"
        }));

    private ClothingItemController CreateController()
    {
        var controller = new ClothingItemController(
            _itemsMock.Object,
            _validator);

        var identity = new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.NameIdentifier, TestUserId)
        }, "TestAuth");

        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(identity)
            }
        };

        return controller;
    }

    private static CreateClothingItemRequest CreateRequest(
        string imageUrl) =>
        new(
            "Jacket",
            imageUrl,
            "outerwear",
            "Black",
            "winter",
            null);

    [Fact]
    public async Task GetAll_ReturnsItemsFromRepositoryForCurrentUser()
    {
        _itemsMock.Setup(r => r.GetAllForUserAsync(
                TestUserId, null, null))
            .ReturnsAsync(new List<ClothingItem>
            {
                new()
                {
                    Id = "1",
                    UserId = TestUserId,
                    Name = "Shirt",
                    ImageUrl = ValidImageUrl,
                    Category = "top",
                    Color = "blue"
                }
            });

        var controller = CreateController();

        var result = await controller.GetAll(null, null);

        var ok = result.Result.Should()
            .BeOfType<OkObjectResult>().Subject;

        var items = ok.Value
            .Should()
            .BeAssignableTo<IEnumerable<ClothingItemResponse>>()
            .Subject;

        items.Should().ContainSingle(i => i.Name == "Shirt");
    }

    [Fact]
    public async Task GetById_WhenNotFound_ReturnsNotFound()
    {
        _itemsMock.Setup(r => r.GetByIdAsync(
                "missing-id", TestUserId))
            .ReturnsAsync((ClothingItem?)null);

        var controller = CreateController();

        var result = await controller.GetById("missing-id");

        result.Result.Should().BeOfType<NotFoundResult>();
    }

    [Fact]
    public async Task Create_LowercasesColorBeforeSaving()
    {
        var controller = CreateController();

        await controller.Create(CreateRequest(ValidImageUrl));

        _itemsMock.Verify(r => r.CreateAsync(
            It.Is<ClothingItem>(
                i => i.Color == "black" &&
                     i.UserId == TestUserId &&
                     i.ImageUrl == ValidImageUrl)),
            Times.Once);
    }

    [Fact]
    public async Task Create_WithNoSeasonProvided_DefaultsToAllSeason()
    {
        var controller = CreateController();

        var request = new CreateClothingItemRequest(
            "Jacket",
            ValidImageUrl,
            "outerwear",
            "black",
            null,
            null);

        await controller.Create(request);

        _itemsMock.Verify(r => r.CreateAsync(
            It.Is<ClothingItem>(
                i => i.Season == "all-season")),
            Times.Once);
    }

    [Fact]
    public async Task Create_WithInvalidImageUrl_ReturnsBadRequest()
    {
        var controller = CreateController();

        var result = await controller.Create(
            CreateRequest("https://example.com/external.jpg"));

        result.Result.Should().BeOfType<BadRequestObjectResult>();

        _itemsMock.Verify(
            r => r.CreateAsync(It.IsAny<ClothingItem>()),
            Times.Never);
    }

    [Fact]
    public async Task Update_WhenRepositoryReportsNoMatch_ReturnsNotFound()
    {
        _itemsMock.Setup(r => r.GetByIdAsync(
                "missing-id", TestUserId))
            .ReturnsAsync((ClothingItem?)null);

        var controller = CreateController();

        var result = await controller.Update(
            "missing-id",
            CreateRequest(ValidImageUrl));

        result.Should().BeOfType<NotFoundResult>();

        _itemsMock.Verify(
            r => r.UpdateAsync(
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<ClothingItem>()),
            Times.Never);
    }

    [Fact]
    public async Task Update_WhenImageUrlIsUnchanged_AllowsLegacyUrl()
    {
        _itemsMock.Setup(r => r.GetByIdAsync(
                "item-1", TestUserId))
            .ReturnsAsync(new ClothingItem
            {
                Id = "item-1",
                UserId = TestUserId,
                Name = "Old Jacket",
                ImageUrl = LegacyImageUrl
            });

        _itemsMock.Setup(r => r.UpdateAsync(
                "item-1",
                TestUserId,
                It.IsAny<ClothingItem>()))
            .ReturnsAsync(true);

        var controller = CreateController();

        var result = await controller.Update(
            "item-1",
            CreateRequest(LegacyImageUrl));

        result.Should().BeOfType<NoContentResult>();

        _itemsMock.Verify(r => r.UpdateAsync(
            "item-1",
            TestUserId,
            It.Is<ClothingItem>(
                i => i.ImageUrl == LegacyImageUrl)),
            Times.Once);
    }

    [Fact]
    public async Task Update_WhenChangedImageUrlIsInvalid_ReturnsBadRequest()
    {
        _itemsMock.Setup(r => r.GetByIdAsync(
                "item-1", TestUserId))
            .ReturnsAsync(new ClothingItem
            {
                Id = "item-1",
                UserId = TestUserId,
                ImageUrl = LegacyImageUrl
            });

        var controller = CreateController();

        var result = await controller.Update(
            "item-1",
            CreateRequest("https://example.com/external.jpg"));

        result.Should().BeOfType<BadRequestObjectResult>();

        _itemsMock.Verify(
            r => r.UpdateAsync(
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<ClothingItem>()),
            Times.Never);
    }

    [Fact]
    public async Task Update_WhenChangedImageUrlIsValid_ReturnsNoContent()
    {
        _itemsMock.Setup(r => r.GetByIdAsync(
                "item-1", TestUserId))
            .ReturnsAsync(new ClothingItem
            {
                Id = "item-1",
                UserId = TestUserId,
                ImageUrl = LegacyImageUrl
            });

        _itemsMock.Setup(r => r.UpdateAsync(
                "item-1",
                TestUserId,
                It.IsAny<ClothingItem>()))
            .ReturnsAsync(true);

        var controller = CreateController();

        var result = await controller.Update(
            "item-1",
            CreateRequest(ValidImageUrl));

        result.Should().BeOfType<NoContentResult>();
    }

    [Fact]
    public async Task Delete_WhenRepositoryReportsDeleted_ReturnsNoContent()
    {
        _itemsMock.Setup(r => r.DeleteAsync(
                "item-1", TestUserId))
            .ReturnsAsync(true);

        var controller = CreateController();

        var result = await controller.Delete("item-1");

        result.Should().BeOfType<NoContentResult>();
    }

    [Fact]
    public async Task Delete_WhenRepositoryReportsNothingDeleted_ReturnsNotFound()
    {
        _itemsMock.Setup(r => r.DeleteAsync(
                "missing-id", TestUserId))
            .ReturnsAsync(false);

        var controller = CreateController();

        var result = await controller.Delete("missing-id");

        result.Should().BeOfType<NotFoundResult>();
    }
}
