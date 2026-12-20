using FluentAssertions;
using Microsoft.Extensions.Options;
using WardrobeApi.Models;
using WardrobeApi.Services;

namespace WardrobeApi.Tests.UnitTests;

public class MongoDbSettingsValidatorTests
{
    private readonly MongoDbSettingsValidator _validator = new();

    [Fact]
    public void Validate_WithValidSettings_Succeeds()
    {
        var settings = new MongoDbSettings
        {
            ConnectionString = "mongodb://localhost:27017",
            DatabaseName = "WardrobeDb"
        };

        var result = _validator.Validate(
            Options.DefaultName,
            settings);

        result.Succeeded.Should().BeTrue();
    }

    [Fact]
    public void Validate_WithMissingConnectionString_Fails()
    {
        var settings = new MongoDbSettings
        {
            ConnectionString = "",
            DatabaseName = "WardrobeDb"
        };

        var result = _validator.Validate(
            Options.DefaultName,
            settings);

        result.Failed.Should().BeTrue();
        result.Failures.Should().Contain(
            "MongoDb:ConnectionString is required.");
    }

    [Fact]
    public void Validate_WithInvalidConnectionString_Fails()
    {
        var settings = new MongoDbSettings
        {
            ConnectionString = "not-a-mongodb-connection-string",
            DatabaseName = "WardrobeDb"
        };

        var result = _validator.Validate(
            Options.DefaultName,
            settings);

        result.Failed.Should().BeTrue();
    }

    [Fact]
    public void Validate_WithMissingDatabaseName_Fails()
    {
        var settings = new MongoDbSettings
        {
            ConnectionString = "mongodb://localhost:27017",
            DatabaseName = ""
        };

        var result = _validator.Validate(
            Options.DefaultName,
            settings);

        result.Failed.Should().BeTrue();
        result.Failures.Should().Contain(
            "MongoDb:DatabaseName is required.");
    }
}
