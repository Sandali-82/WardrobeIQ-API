using WardrobeApi.Models;

namespace WardrobeApi.Repositories;

public interface IUserRepository
{
    Task<User?> GetByEmailAsync(string email);
    Task<User?> GetByIdAsync(string id);
    Task CreateAsync(User user);

    // Atomically validates and consumes the email confirmation token.
    // Returns the confirmed user, or null if invalid, expired or already used.
    Task<User?> ConfirmEmailAsync(
        string userId,
        string tokenHash,
        DateTime nowUtc);

    // Atomically issues a new confirmation token only when the resend
    // cooldown has elapsed and the user's email is still unconfirmed.
    Task<bool> TrySetEmailConfirmationTokenAsync(
        string userId,
        string tokenHash,
        DateTime expiresAtUtc,
        DateTime sentAtUtc,
        DateTime cooldownCutoffUtc);

    // True if some OTHER user already has this email.
    Task<bool> EmailInUseByAnotherUserAsync(
        string email,
        string excludingUserId);

    Task UpdateProfileAsync(
        string userId,
        string? name,
        string? email);

    Task<User?> UpdatePasswordHashAsync(
        string userId,
        string newPasswordHash);

    Task SetPasswordResetTokenAsync(
        string userId,
        string tokenHash,
        DateTime expiresAtUtc);

    Task ResetPasswordAsync(
        string userId,
        string newPasswordHash);

    Task UpdateFaceShapeAsync(string userId, string shape);
    Task UpdateBodyShapeAsync(string userId, string shape);
    Task UpdateSkinUndertoneAsync(string userId, string undertone);

    // Sets the pending email and one-time token for confirming the change.
    Task SetPendingEmailChangeAsync(
        string userId,
        string pendingEmail,
        string tokenHash,
        DateTime expiresAtUtc);

    // Changes the email, increments TokenVersion and clears confirmation data.
    Task<bool> ConfirmEmailChangeAsync(
        string userId,
        string tokenHash,
        DateTime nowUtc);
}
