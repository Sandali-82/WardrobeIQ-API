using FluentAssertions;
using Microsoft.Extensions.Options;
using WardrobeApi.Models;
using WardrobeApi.Services;

namespace WardrobeApi.Tests.UnitTests;

public class PublicApiSettingsValidatorTests
{
    private readonly PublicApiSettingsValidator _validator = new();

    [Theory]
    [InlineData("https://wardrobeiq-api.onrender.com")]
    [InlineData("https://api.example.com/")]
    public void Validate_WithValidHttpsBaseUrl_Succeeds(string baseUrl)
    {
        var settings = new PublicApiSettings
        {
            BaseUrl = baseUrl
        };

        var result = _validator.Validate(
            Options.DefaultName,
            settings);

        result.Succeeded.Should().BeTrue();
    }

    [Fact]
    public void Validate_WithHttpUrl_Fails()
    {
        var settings = new PublicApiSettings
        {
            BaseUrl = "http://api.example.com"
        };

        var result = _validator.Validate(
            Options.DefaultName,
            settings);

        result.Failed.Should().BeTrue();
        result.Failures.Should().Contain(
            "PublicApi:BaseUrl must be a valid absolute HTTPS URL.");
    }

    [Fact]
    public void Validate_WithEmptyBaseUrl_Fails()
    {
        var settings = new PublicApiSettings
        {
            BaseUrl = ""
        };

        var result = _validator.Validate(
            Options.DefaultName,
            settings);

        result.Failed.Should().BeTrue();
        result.Failures.Should().Contain(
            "PublicApi:BaseUrl is required.");
    }

    [Theory]
    [InlineData("api.example.com")]
    [InlineData("/api")]
    public void Validate_WithRelativeUrl_Fails(string baseUrl)
    {
        var settings = new PublicApiSettings
        {
            BaseUrl = baseUrl
        };

        var result = _validator.Validate(
            Options.DefaultName,
            settings);

        result.Failed.Should().BeTrue();
        result.Failures.Should().Contain(
            "PublicApi:BaseUrl must be a valid absolute HTTPS URL.");
    }

    [Theory]
    [InlineData("https://user:pass@api.example.com")]
    [InlineData("https://api.example.com?next=/other")]
    [InlineData("https://api.example.com#fragment")]
    public void Validate_WithCredentialsQueryOrFragment_Fails(string baseUrl)
    {
        var settings = new PublicApiSettings
        {
            BaseUrl = baseUrl
        };

        var result = _validator.Validate(
            Options.DefaultName,
            settings);

        result.Failed.Should().BeTrue();
        result.Failures.Should().Contain(
            "PublicApi:BaseUrl must not contain credentials, query strings, or fragments.");
    }

    [Fact]
    public void Validate_WithLeadingOrTrailingWhitespace_Fails()
    {
        var settings = new PublicApiSettings
        {
            BaseUrl = " https://api.example.com "
        };

        var result = _validator.Validate(
            Options.DefaultName,
            settings);

        result.Failed.Should().BeTrue();
        result.Failures.Should().Contain(
            "PublicApi:BaseUrl must not contain leading or trailing whitespace.");
    }
}

