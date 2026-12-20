using FluentAssertions;
using Microsoft.Extensions.Options;
using WardrobeApi.Models;
using WardrobeApi.Services;

namespace WardrobeApi.Tests.UnitTests;

public class CloudinarySettingsValidatorTests
{
    private readonly CloudinarySettingsValidator _validator = new();

    [Fact]
    public void Validate_WithValidSettings_Succeeds()
    {
        var settings = new CloudinarySettings
        {
            CloudName = "test-cloud",
            ApiKey = "test-api-key",
            ApiSecret = "test-api-secret"
        };

        var result = _validator.Validate(
            Options.DefaultName, settings);

        result.Succeeded.Should().BeTrue();
    }

    [Fact]
    public void Validate_WithMissingCloudName_Fails()
    {
        var settings = new CloudinarySettings
        {
            ApiKey = "test-api-key",
            ApiSecret = "test-api-secret"
        };

        var result = _validator.Validate(
            Options.DefaultName, settings);

        result.Failed.Should().BeTrue();
        result.Failures.Should().Contain(
            "Cloudinary:CloudName is required.");
    }

    [Fact]
    public void Validate_WithMissingApiKey_Fails()
    {
        var settings = new CloudinarySettings
        {
            CloudName = "test-cloud",
            ApiSecret = "test-api-secret"
        };

        var result = _validator.Validate(
            Options.DefaultName, settings);

        result.Failed.Should().BeTrue();
        result.Failures.Should().Contain(
            "Cloudinary:ApiKey is required.");
    }

    [Fact]
    public void Validate_WithMissingApiSecret_Fails()
    {
        var settings = new CloudinarySettings
        {
            CloudName = "test-cloud",
            ApiKey = "test-api-key"
        };

        var result = _validator.Validate(
            Options.DefaultName, settings);

        result.Failed.Should().BeTrue();
        result.Failures.Should().Contain(
            "Cloudinary:ApiSecret is required.");
    }
}
