using FluentAssertions;
using WardrobeApi.Services;

namespace WardrobeApi.Tests.UnitTests.Services;

public class PasswordResetTokenTests
{
    [Fact]
    public void Generate_ReturnsA64CharacterLowercaseHexString()
    {
        var token = PasswordResetToken.Generate();

        token.Should().HaveLength(64);
        token.Should().MatchRegex("^[0-9a-f]{64}$");
    }

    [Fact]
    public void Generate_ReturnsADifferentTokenEachTime()
    {
        var tokens = Enumerable.Range(0, 20).Select(_ => PasswordResetToken.Generate()).ToList();

        tokens.Distinct().Should().HaveCount(20);
    }

    [Fact]
    public void Hash_MatchesTheKnownSha256OfTheInput()
    {
        // Standard SHA-256 test vector for "abc".
        PasswordResetToken.Hash("abc").Should()
            .Be("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad");
    }

    [Fact]
    public void Hash_IsDeterministicAndDiffersFromTheToken()
    {
        var token = PasswordResetToken.Generate();

        PasswordResetToken.Hash(token).Should().Be(PasswordResetToken.Hash(token));
        PasswordResetToken.Hash(token).Should().NotBe(token);
    }

    [Fact]
    public void Matches_WithTheOriginalToken_ReturnsTrue()
    {
        var token = PasswordResetToken.Generate();

        PasswordResetToken.Matches(token, PasswordResetToken.Hash(token)).Should().BeTrue();
    }

    [Fact]
    public void Matches_WithADifferentToken_ReturnsFalse()
    {
        var stored = PasswordResetToken.Hash(PasswordResetToken.Generate());

        PasswordResetToken.Matches(PasswordResetToken.Generate(), stored).Should().BeFalse();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void Matches_WhenNoHashIsStored_ReturnsFalse(string? storedHash)
    {
        PasswordResetToken.Matches("any-token", storedHash).Should().BeFalse();
    }
}
