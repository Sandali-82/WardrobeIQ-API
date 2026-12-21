using Microsoft.Extensions.Logging;
using WardrobeApi.Repositories;

namespace WardrobeApi.Services;

public class TokenVersionValidator : ITokenVersionValidator
{
    private readonly IUserRepository _users;
    private readonly ILogger<TokenVersionValidator> _logger;

    public TokenVersionValidator(
        IUserRepository users,
        ILogger<TokenVersionValidator> logger)
    {
        _users = users;
        _logger = logger;
    }

    public async Task<bool> IsValidAsync(
        string userId,
        int tokenVersion)
    {
        try
        {
            var user = await _users.GetByIdAsync(userId);

            return user != null &&
                   user.TokenVersion == tokenVersion;
        }
        catch (Exception ex)
        {
            _logger.LogError(
                "TokenVersion validation failed. Exception type: {ExceptionType}",
                ex.GetType().Name);

            // Fail closed when database validation fails.
            return false;
        }
    }
}
