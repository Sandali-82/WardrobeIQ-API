namespace WardrobeApi.Services;

public interface ITokenVersionValidator
{
    Task<bool> IsValidAsync(string userId, int tokenVersion);
}
