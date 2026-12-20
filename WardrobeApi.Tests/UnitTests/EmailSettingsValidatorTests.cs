using FluentAssertions;
using Microsoft.Extensions.Options;
using WardrobeApi.Models;
using WardrobeApi.Services;

namespace WardrobeApi.Tests.UnitTests;

public class EmailSettingsValidatorTests
{
    private readonly EmailSettingsValidator _validator = new();

    [Fact]
    public void Validate_WithValidSettings_Succeeds()
    {
        var settings = new EmailSettings
        {
            SenderName = "WardrobeIQ Test",
            SenderEmail = "test@example.com",
            BrevoApiKey = "test-brevo-api-key"
        };

        var result = _validator.Validate(
            Options.DefaultName, settings);

        result.Succeeded.Should().BeTrue();
    }

    [Fact]
    public void Validate_WithMissingSenderEmail_Fails()
    {
        var settings = new EmailSettings
        {
            SenderEmail = "",
            BrevoApiKey = "test-brevo-api-key"
        };

        var result = _validator.Validate(
            Options.DefaultName, settings);

        result.Failed.Should().BeTrue();
        result.Failures.Should().Contain(
            "EmailSettings:SenderEmail is required.");
    }

    [Fact]
    public void Validate_WithInvalidSenderEmail_Fails()
    {
        var settings = new EmailSettings
        {
            SenderEmail = "your-personal-email",
            BrevoApiKey = "test-brevo-api-key"
        };

        var result = _validator.Validate(
            Options.DefaultName, settings);

        result.Failed.Should().BeTrue();
    }

    [Theory]
    [InlineData("")]
    [InlineData("your-brevo-api-key")]
    [InlineData("<your Brevo API key>")]
    public void Validate_WithMissingOrPlaceholderApiKey_Fails(
        string apiKey)
    {
        var settings = new EmailSettings
        {
            SenderEmail = "test@example.com",
            BrevoApiKey = apiKey
        };

        var result = _validator.Validate(
            Options.DefaultName, settings);

        result.Failed.Should().BeTrue();
    }
}
