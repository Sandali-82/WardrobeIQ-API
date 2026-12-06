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

public class SuggestionControllerUnitTests
{
    private readonly Mock<IClothingItemRepository> _itemsMock = new();
    private readonly Mock<IUserRepository> _usersMock = new();
    private readonly Mock<IGeminiService> _geminiMock = new();
    private const string TestUserId = "user-1";

    private SuggestionController CreateController()
    {
        var controller = new SuggestionController(_itemsMock.Object, _usersMock.Object, _geminiMock.Object);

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

    private string GetAnAllowedOccasion()
    {
        var controller = CreateController();
        var actionResult = controller.GetOccasionTypes();
        // The action does `return Ok(...)`, which sets .Result (an
        // OkObjectResult) rather than .Value on ActionResult<T> - .Value
        // is only populated when returning the bare T directly.
        var okResult = (OkObjectResult)actionResult.Result!;
        var occasions = (string[])okResult.Value!;
        return occasions.First();
    }

    [Fact]
    public async Task SuggestForOccasion_WithInvalidOccasion_ReturnsBadRequestWithoutQueryingWardrobe()
    {
        var controller = CreateController();
        var request = new OccasionSuggestionRequest(Occasion: "not-a-real-occasion-xyz", Notes: null);

        var result = await controller.SuggestForOccasion(request);

        result.Result.Should().BeOfType<BadRequestObjectResult>();
        _itemsMock.Verify(r => r.GetAllForUserAsync(
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task SuggestForOccasion_WithEmptyWardrobe_ReturnsBadRequestWithoutCallingGemini()
    {
        var occasion = GetAnAllowedOccasion();
        _itemsMock.Setup(r => r.GetAllForUserAsync(TestUserId, null, null))
            .ReturnsAsync(new List<ClothingItem>());
        var controller = CreateController();
        var request = new OccasionSuggestionRequest(Occasion: occasion, Notes: null);

        var result = await controller.SuggestForOccasion(request);

        result.Result.Should().BeOfType<BadRequestObjectResult>();
        _geminiMock.Verify(g => g.SuggestOutfitAsync(
            It.IsAny<List<ClothingItem>>(), It.IsAny<string>(), It.IsAny<string>(),
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task SuggestForOccasion_WhenGeminiReturnsIdNotInWardrobe_FiltersItOut()
    {
        var occasion = GetAnAllowedOccasion();
        var wardrobe = new List<ClothingItem>
        {
            new() { Id = "real-item", UserId = TestUserId, Name = "Shirt", ImageUrl = "x", Category = "top", Color = "blue" }
        };
        _itemsMock.Setup(r => r.GetAllForUserAsync(TestUserId, null, null)).ReturnsAsync(wardrobe);
        _usersMock.Setup(r => r.GetByIdAsync(TestUserId)).ReturnsAsync((User?)null);
        _geminiMock.Setup(g => g.SuggestOutfitAsync(
                wardrobe, occasion, null, null, null, null))
            .ReturnsAsync((new List<string> { "real-item", "hallucinated-id" }, "explanation"));
        var controller = CreateController();
        var request = new OccasionSuggestionRequest(Occasion: occasion, Notes: null);

        var result = await controller.SuggestForOccasion(request);

        var ok = result.Result.Should().BeOfType<OkObjectResult>().Subject;
        var response = ok.Value.Should().BeOfType<OutfitSuggestionResponse>().Subject;
        response.SuggestedItemIds.Should().ContainSingle().Which.Should().Be("real-item");
    }

    [Fact]
    public async Task SuggestForOccasion_WhenGeminiThrows_ReturnsBadGateway()
    {
        var occasion = GetAnAllowedOccasion();
        var wardrobe = new List<ClothingItem>
        {
            new() { Id = "item-1", UserId = TestUserId, Name = "Shirt", ImageUrl = "x", Category = "top", Color = "blue" }
        };
        _itemsMock.Setup(r => r.GetAllForUserAsync(TestUserId, null, null)).ReturnsAsync(wardrobe);
        _usersMock.Setup(r => r.GetByIdAsync(TestUserId)).ReturnsAsync((User?)null);
        _geminiMock.Setup(g => g.SuggestOutfitAsync(
                It.IsAny<List<ClothingItem>>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
            .ThrowsAsync(new InvalidOperationException("Gemini down"));
        var controller = CreateController();
        var request = new OccasionSuggestionRequest(Occasion: occasion, Notes: null);

        var result = await controller.SuggestForOccasion(request);

        result.Result.Should().BeOfType<ObjectResult>()
            .Which.StatusCode.Should().Be(502);
    }

    [Fact]
    public void GetOccasionTypes_ReturnsNonEmptyList()
    {
        var controller = CreateController();

        var result = controller.GetOccasionTypes();

        var ok = result.Result.Should().BeOfType<OkObjectResult>().Subject;
        ok.Value.Should().NotBeNull();
        ((string[])ok.Value!).Should().NotBeEmpty();
    }
}