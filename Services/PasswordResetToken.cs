using System.Security.Cryptography;
using System.Text;

namespace WardrobeApi.Services;

// Helpers for the one-time password reset token. The raw token is only ever
// sent by email; the database stores its SHA-256 hash.
public static class PasswordResetToken
{
    public static string Generate() =>
        Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();

    public static string Hash(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant();

    // Constant-time comparison so response timing reveals nothing about the hash.
    public static bool Matches(string token, string? storedHash)
    {
        if (string.IsNullOrEmpty(storedHash)) return false;

        var expected = Encoding.UTF8.GetBytes(storedHash);
        var actual = Encoding.UTF8.GetBytes(Hash(token));
        return CryptographicOperations.FixedTimeEquals(expected, actual);
    }
}
