using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using WardrobeApi.Repositories;
using WardrobeApi.Services;

namespace WardrobeApi.Tests.UnitTests.Services;

public class TokenVersionValidatorTests
{
    private readonly Mock<IUserRepository> _usersMock = new();

    private TokenVersionValidator CreateValidator()
    {
        return new TokenVersionValidator(
            _usersMock.Object,
            NullLogger<TokenVersionValidator>.Instance);
    }

    [Fact]
    public async Task IsValidAsync_WhenDatabaseFails_ReturnsFalse()
    {
        _usersMock
            .Setup(r => r.GetByIdAsync("user-1"))
            .ThrowsAsync(new InvalidOperationException(
                "Simulated database failure"));

        var validator = CreateValidator();

        var result = await validator.IsValidAsync("user-1", 0);

        result.Should().BeFalse();
    }
}
