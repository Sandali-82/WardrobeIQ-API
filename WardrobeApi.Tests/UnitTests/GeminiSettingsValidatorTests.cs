using FluentAssertions;
using Microsoft.Extensions.Options;
using WardrobeApi.Models;
using WardrobeApi.Services;

namespace WardrobeApi.Tests.UnitTests;

public class GeminiSettingsValidatorTests
{
    private readonly GeminiSettingsValidator _validator = new();

    [Fact]
    public void Validate_WithValidSettings_Succeeds()
    {
        var settings = new GeminiSettings
        {
            ApiKey = "test-gemini-api-key"
        };

        var result = _validator.Validate(
            Options.DefaultName, settings);

        result.Succeeded.Should().BeTrue();
    }

    [Fact]
    public void Validate_WithMissingApiKey_Fails()
    {
        var settings = new GeminiSettings
        {
            ApiKey = ""
        };

        var result = _validator.Validate(
            Options.DefaultName, settings);

        result.Failed.Should().BeTrue();
    }

    [Fact]
    public void Validate_WithPlaceholderApiKey_Fails()
    {
        var settings = new GeminiSettings
        {
            ApiKey = "your-gemini-api-key-here"
        };

        var result = _validator.Validate(
            Options.DefaultName, settings);

        result.Failed.Should().BeTrue();
    }
}
