using FluentAssertions;
using Microsoft.Extensions.Options;
using WardrobeApi.Models;
using WardrobeApi.Services;

namespace WardrobeApi.Tests.UnitTests;

public class JwtSettingsValidatorTests
{
    private readonly JwtSettingsValidator _validator = new();

    [Fact]
    public void Validate_WithValidSettings_Succeeds()
    {
        var settings = new JwtSettings
        {
            Key = "a-strong-test-signing-key-with-more-than-32-bytes",
            Issuer = "WardrobeApi",
            Audience = "WardrobeApiUsers"
        };

        var result = _validator.Validate(
            Options.DefaultName,
            settings);

        result.Succeeded.Should().BeTrue();
    }

    [Fact]
    public void Validate_WithMissingKey_Fails()
    {
        var settings = new JwtSettings
        {
            Key = "",
            Issuer = "WardrobeApi",
            Audience = "WardrobeApiUsers"
        };

        var result = _validator.Validate(
            Options.DefaultName,
            settings);

        result.Failed.Should().BeTrue();
        result.Failures.Should().Contain(
            "Jwt:Key is required.");
    }

    [Fact]
    public void Validate_WithShortKey_Fails()
    {
        var settings = new JwtSettings
        {
            Key = "short-key",
            Issuer = "WardrobeApi",
            Audience = "WardrobeApiUsers"
        };

        var result = _validator.Validate(
            Options.DefaultName,
            settings);

        result.Failed.Should().BeTrue();
        result.Failures.Should().Contain(
            "Jwt:Key must be at least 32 bytes for HS256.");
    }

    [Fact]
    public void Validate_WithMissingIssuerAndAudience_Fails()
    {
        var settings = new JwtSettings
        {
            Key = "a-strong-test-signing-key-with-more-than-32-bytes",
            Issuer = "",
            Audience = ""
        };

        var result = _validator.Validate(
            Options.DefaultName,
            settings);

        result.Failed.Should().BeTrue();
        result.Failures.Should().Contain(
            "Jwt:Issuer is required.");
        result.Failures.Should().Contain(
            "Jwt:Audience is required.");
    }
}
