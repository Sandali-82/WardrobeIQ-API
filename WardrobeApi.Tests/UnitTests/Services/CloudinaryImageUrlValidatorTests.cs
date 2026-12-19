using FluentAssertions;
using Microsoft.Extensions.Options;
using WardrobeApi.Models;
using WardrobeApi.Services;

namespace WardrobeApi.Tests.UnitTests.Services;

public class CloudinaryImageUrlValidatorTests
{
    private const string CloudName = "avb2kr31";
    private const string UserId = "user-1";

    private readonly CloudinaryImageUrlValidator _validator =
        new(Options.Create(new CloudinarySettings
        {
            CloudName = CloudName
        }));

    private const string GuidValue =
        "0123456789abcdef0123456789abcdef";

    private static string ValidUrl(
        string? version = "v1234567890") =>
        $"https://res.cloudinary.com/{CloudName}/image/upload/" +
        $"{(version == null ? "" : version + "/")}" +
        $"wardrobe/{UserId}/{GuidValue}.jpg";

    [Fact]
    public void ValidCloudinaryUrl_WithVersion_IsAccepted()
    {
        _validator.IsValidForUser(ValidUrl(), UserId)
            .Should().BeTrue();
    }

    [Fact]
    public void ValidCloudinaryUrl_WithoutVersion_IsAccepted()
    {
        _validator.IsValidForUser(
            ValidUrl(version: null), UserId)
            .Should().BeTrue();
    }

    [Theory]
    [InlineData("https://example.com/image.jpg")]
    [InlineData("https://res.cloudinary.com.evil.com/avb2kr31/image/upload/wardrobe/user-1/0123456789abcdef0123456789abcdef.jpg")]
    [InlineData("http://res.cloudinary.com/avb2kr31/image/upload/wardrobe/user-1/0123456789abcdef0123456789abcdef.jpg")]
    [InlineData("https://res.cloudinary.com/othercloud/image/upload/wardrobe/user-1/0123456789abcdef0123456789abcdef.jpg")]
    [InlineData("https://res.cloudinary.com/avb2kr31/video/upload/wardrobe/user-1/0123456789abcdef0123456789abcdef.jpg")]
    [InlineData("https://res.cloudinary.com/avb2kr31/image/upload/wardrobe/other-user/0123456789abcdef0123456789abcdef.jpg")]
    [InlineData("https://res.cloudinary.com/avb2kr31/image/upload/wardrobe/user-1/not-a-guid.jpg")]
    [InlineData("https://res.cloudinary.com/avb2kr31/image/upload/wardrobe/user-1/0123456789abcdef0123456789abcdef.exe")]
    [InlineData("https://res.cloudinary.com/avb2kr31/image/upload/wardrobe/user-1/0123456789abcdef0123456789abcdef.jpg/extra")]
    public void InvalidCloudinaryUrl_IsRejected(string url)
    {
        _validator.IsValidForUser(url, UserId)
            .Should().BeFalse();
    }

    [Fact]
    public void CloudinaryUrl_WithQueryString_IsRejected()
    {
        _validator.IsValidForUser(
            ValidUrl() + "?other=value", UserId)
            .Should().BeFalse();
    }

    [Fact]
    public void CloudinaryUrl_WithFragment_IsRejected()
    {
        _validator.IsValidForUser(
            ValidUrl() + "#fragment", UserId)
            .Should().BeFalse();
    }

    [Fact]
    public void CloudinaryUrl_WithUserInfo_IsRejected()
    {
        var url =
            "https://attacker@res.cloudinary.com/" +
            $"{CloudName}/image/upload/wardrobe/{UserId}/{GuidValue}.jpg";

        _validator.IsValidForUser(url, UserId)
            .Should().BeFalse();
    }

    [Fact]
    public void CloudinaryUrl_WithUnexpectedPort_IsRejected()
    {
        var url =
            $"https://res.cloudinary.com:8443/{CloudName}/image/upload/" +
            $"wardrobe/{UserId}/{GuidValue}.jpg";

        _validator.IsValidForUser(url, UserId)
            .Should().BeFalse();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not-a-url")]
    public void InvalidOrEmptyUrl_IsRejected(string? url)
    {
        _validator.IsValidForUser(url, UserId)
            .Should().BeFalse();
    }
}
