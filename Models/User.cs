
using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace WardrobeApi.Models;

[BsonIgnoreExtraElements]
public class User
{
    [BsonId]
    [BsonRepresentation(BsonType.ObjectId)]
    public string Id { get; set; } = null!;

    public string Name { get; set; } = null!;

    public string Email { get; set; } = null!;

    public string PasswordHash { get; set; } = null!;

    public int TokenVersion { get; set; } = 0;

    // Set once the user runs the face-shape calculator; reused on every
    // future suggestion request so they don't have to re-enter measurements.
    public string? FaceShape { get; set; }
    public string? BodyShape { get; set; }
    public string? SkinUndertone { get; set; }

    // Email confirmation - only the SHA-256 hash of the token is stored.
    public bool EmailConfirmed { get; set; } = false;
    public string? EmailConfirmationTokenHash { get; set; }
    public DateTime? EmailConfirmationTokenExpiresAt { get; set; }
    public DateTime? EmailConfirmationLastSentAt { get; set; }

    // Email change verification
    public string? PendingEmail { get; set; }
    public string? EmailChangeTokenHash { get; set; }
    public DateTime? EmailChangeTokenExpiresAt { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    // Password reset - only the SHA-256 hash of the emailed token is stored.
    public string? PasswordResetTokenHash { get; set; }
    public DateTime? PasswordResetExpiresAt { get; set; }
}
