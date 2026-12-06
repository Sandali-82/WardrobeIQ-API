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

// Fills the gaps in SuggestionControllerUnitTests: the plain success path,
// and proof that the user's saved profile (face shape, body shape,
// undertone) and the request notes are actually handed to Gemini.
public class SuggestionControllerProfileUnitTests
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
        var okResult = (OkObjectResult)CreateController().GetOccasionTypes().Result!;
        return ((string[])okResult.Value!).First();
    }

    private static ClothingItem Item(string id) =>
        new() { Id = id, UserId = TestUserId, Name = "Item " + id, ImageUrl = "x", Category = "top", Color = "blue" };

    [Fact]
    public async Task SuggestForOccasion_WithSavedProfile_PassesProfileAndNotesToGemini()
    {
        var occasion = GetAnAllowedOccasion();
        var wardrobe = new List<ClothingItem> { Item("item-1") };
        _itemsMock.Setup(r => r.GetAllForUserAsync(TestUserId, null, null)).ReturnsAsync(wardrobe);
        _usersMock.Setup(r => r.GetByIdAsync(TestUserId)).ReturnsAsync(new User
        {
            Id = TestUserId,
            Name = "X",
            Email = "x@x.com",
            PasswordHash = "h",
            FaceShape = "round",
            BodyShape = "hourglass",
            SkinUndertone = "warm"
        });
        _geminiMock.Setup(g => g.SuggestOutfitAsync(
                It.IsAny<List<ClothingItem>>(), occasion, "outdoor event", "round", "hourglass", "warm"))
            .ReturnsAsync((new List<string> { "item-1" }, "explanation"));
        var controller = CreateController();
        var request = new OccasionSuggestionRequest(Occasion: occasion, Notes: "outdoor event");

        var result = await controller.SuggestForOccasion(request);

        result.Result.Should().BeOfType<OkObjectResult>();
        _geminiMock.Verify(g => g.SuggestOutfitAsync(
            It.IsAny<List<ClothingItem>>(), occasion, "outdoor event", "round", "hourglass", "warm"), Times.Once);
    }

    [Fact]
    public async Task SuggestForOccasion_WhenGeminiReturnsOnlyValidIds_ReturnsAllOfThemWithExplanation()
    {
        var occasion = GetAnAllowedOccasion();
        var wardrobe = new List<ClothingItem> { Item("item-1"), Item("item-2"), Item("item-3") };
        _itemsMock.Setup(r => r.GetAllForUserAsync(TestUserId, null, null)).ReturnsAsync(wardrobe);
        _usersMock.Setup(r => r.GetByIdAsync(TestUserId)).ReturnsAsync((User?)null);
        _geminiMock.Setup(g => g.SuggestOutfitAsync(
                It.IsAny<List<ClothingItem>>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
            .ReturnsAsync((new List<string> { "item-1", "item-3" }, "Looks great together."));
        var controller = CreateController();
        var request = new OccasionSuggestionRequest(Occasion: occasion, Notes: null);

        var result = await controller.SuggestForOccasion(request);

        var ok = result.Result.Should().BeOfType<OkObjectResult>().Subject;
        var response = ok.Value.Should().BeOfType<OutfitSuggestionResponse>().Subject;
        response.SuggestedItemIds.Should().BeEquivalentTo(new[] { "item-1", "item-3" });
        response.Explanation.Should().Be("Looks great together.");
    }
}
