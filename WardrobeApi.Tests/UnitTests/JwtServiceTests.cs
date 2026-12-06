using FluentAssertions;
using Microsoft.Extensions.Configuration;
using System.IdentityModel.Tokens.Jwt;
using WardrobeApi.Models;
using WardrobeApi.Services;

namespace WardrobeApi.Tests.UnitTests;

public class JwtServiceTests
{
    private static JwtService CreateService(bool includeKey = true)
    {
        var settings = new Dictionary<string, string?>
        {
            ["Jwt:Issuer"] = "WardrobeApi",
            ["Jwt:Audience"] = "WardrobeApiUsers",
        };
        if (includeKey)
            settings["Jwt:Key"] = "test-signing-key-not-for-real-use-1234567890";

        var config = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        return new JwtService(config);
    }

    private static User TestUser() => new()
    {
        Id = "abc123",
        Name = "Test User",
        Email = "test@example.com"
    };

    [Fact]
    public void GenerateToken_ContainsUserClaims()
    {
        var token = CreateService().GenerateToken(TestUser());
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(token);

        jwt.Subject.Should().Be("abc123");
        jwt.Claims.First(c => c.Type == "email").Value.Should().Be("test@example.com");
        jwt.Claims.First(c => c.Type == "name").Value.Should().Be("Test User");
    }

    [Fact]
    public void GenerateToken_UsesConfiguredIssuerAndAudience()
    {
        var token = CreateService().GenerateToken(TestUser());
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(token);

        jwt.Issuer.Should().Be("WardrobeApi");
        jwt.Audiences.Should().Contain("WardrobeApiUsers");
    }

    [Fact]
    public void GenerateToken_ExpiresInAboutSevenDays()
    {
        var token = CreateService().GenerateToken(TestUser());
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(token);

        jwt.ValidTo.Should().BeCloseTo(DateTime.UtcNow.AddDays(7), TimeSpan.FromMinutes(1));
    }

    [Fact]
    public void GenerateToken_WithoutSigningKey_Throws()
    {
        var service = CreateService(includeKey: false);

        var act = () => service.GenerateToken(TestUser());

        act.Should().Throw<ArgumentNullException>();
    }
}
