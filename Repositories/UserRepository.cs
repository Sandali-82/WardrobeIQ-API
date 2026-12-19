using MongoDB.Bson;
using MongoDB.Driver;
using WardrobeApi.Models;
using WardrobeApi.Services;

namespace WardrobeApi.Repositories;

// The only class that touches raw MongoDB driver calls for User data.
public class UserRepository : IUserRepository
{
    private readonly MongoDbContext _db;

    public UserRepository(MongoDbContext db)
    {
        _db = db;
    }

    public Task<User?> GetByEmailAsync(string email)
    {
        var filter = Builders<User>.Filter.Eq(
            u => u.Email,
            email.Trim());

        var options = new FindOptions
        {
            Collation = new Collation(
                "en",
                strength: CollationStrength.Secondary)
        };

        return _db.Users
            .Find(filter, options)
            .FirstOrDefaultAsync()!;
    }

    public Task<User?> GetByIdAsync(string id) =>
        _db.Users.Find(u => u.Id == id).FirstOrDefaultAsync()!;

    public Task CreateAsync(User user)
    {
        user.Email = user.Email.Trim();

        return _db.Users.InsertOneAsync(user);
    }

    // Atomically validates and consumes the confirmation token.
    public async Task<User?> ConfirmEmailAsync(
        string userId,
        string tokenHash,
        DateTime nowUtc)
    {
        var filter = Builders<User>.Filter.And(
            Builders<User>.Filter.Eq(u => u.Id, userId),
            Builders<User>.Filter.Eq(u => u.EmailConfirmed, false),
            Builders<User>.Filter.Eq(
                u => u.EmailConfirmationTokenHash,
                tokenHash),
            Builders<User>.Filter.Gt(
                u => u.EmailConfirmationTokenExpiresAt,
                nowUtc)
        );

        var update = Builders<User>.Update.Combine(
            Builders<User>.Update
                .Set(u => u.EmailConfirmed, true)
                .Unset(u => u.EmailConfirmationTokenHash)
                .Unset(u => u.EmailConfirmationTokenExpiresAt)
                .Unset(u => u.EmailConfirmationLastSentAt),

            // Remove the legacy raw-token field from older documents.
            new BsonDocumentUpdateDefinition<User>(
                new BsonDocument("$unset",
                    new BsonDocument("EmailConfirmationToken", "")))
        );

        var options = new FindOneAndUpdateOptions<User>
        {
            ReturnDocument = ReturnDocument.After
        };

        return await _db.Users.FindOneAndUpdateAsync(
            filter,
            update,
            options);
    }

    // Atomically enforces the resend cooldown before issuing a new token.
    public async Task<bool> TrySetEmailConfirmationTokenAsync(
        string userId,
        string tokenHash,
        DateTime expiresAtUtc,
        DateTime sentAtUtc,
        DateTime cooldownCutoffUtc)
    {
        var cooldownElapsed = Builders<User>.Filter.Or(
            Builders<User>.Filter.Eq(
                u => u.EmailConfirmationLastSentAt,
                (DateTime?)null),
            Builders<User>.Filter.Lte(
                u => u.EmailConfirmationLastSentAt,
                cooldownCutoffUtc)
        );

        var filter = Builders<User>.Filter.And(
            Builders<User>.Filter.Eq(u => u.Id, userId),
            Builders<User>.Filter.Eq(u => u.EmailConfirmed, false),
            cooldownElapsed
        );

        var update = Builders<User>.Update.Combine(
            Builders<User>.Update
                .Set(u => u.EmailConfirmationTokenHash, tokenHash)
                .Set(u => u.EmailConfirmationTokenExpiresAt, expiresAtUtc)
                .Set(u => u.EmailConfirmationLastSentAt, sentAtUtc),

            // Remove any legacy raw token from an older document.
            new BsonDocumentUpdateDefinition<User>(
                new BsonDocument("$unset",
                    new BsonDocument("EmailConfirmationToken", "")))
        );

        var result = await _db.Users.UpdateOneAsync(filter, update);

        return result.MatchedCount == 1;
    }

    public async Task<bool> EmailInUseByAnotherUserAsync(
        string email,
        string excludingUserId)
    {
        var normalizedEmail = email.Trim();

        var filter = Builders<User>.Filter.And(
            Builders<User>.Filter.Eq(u => u.Email, normalizedEmail),
            Builders<User>.Filter.Ne(u => u.Id, excludingUserId)
        );

        var options = new FindOptions
        {
            Collation = new Collation(
                "en",
                strength: CollationStrength.Secondary)
        };

        var existing = await _db.Users
            .Find(filter, options)
            .FirstOrDefaultAsync();

        return existing != null;
    }

    public Task UpdateProfileAsync(
        string userId,
        string? name,
        string? email)
    {
        var updates = new List<UpdateDefinition<User>>();

        if (!string.IsNullOrWhiteSpace(name))
            updates.Add(Builders<User>.Update.Set(u => u.Name, name));

        if (!string.IsNullOrWhiteSpace(email))
            updates.Add(Builders<User>.Update.Set(u => u.Email, email));

        if (updates.Count == 0)
            return Task.CompletedTask;

        var combined = Builders<User>.Update.Combine(updates);

        return _db.Users.UpdateOneAsync(u => u.Id == userId, combined);
    }

    public async Task<User?> UpdatePasswordHashAsync(
        string userId,
        string newPasswordHash)
    {
        var update = Builders<User>.Update
            .Set(u => u.PasswordHash, newPasswordHash)
            .Inc(u => u.TokenVersion, 1);

        var options = new FindOneAndUpdateOptions<User>
        {
            ReturnDocument = ReturnDocument.After
        };

        return await _db.Users.FindOneAndUpdateAsync(
            u => u.Id == userId,
            update,
            options);
    }

    public Task SetPasswordResetTokenAsync(
        string userId,
        string tokenHash,
        DateTime expiresAtUtc)
    {
        var update = Builders<User>.Update
            .Set(u => u.PasswordResetTokenHash, tokenHash)
            .Set(u => u.PasswordResetExpiresAt, expiresAtUtc);

        return _db.Users.UpdateOneAsync(u => u.Id == userId, update);
    }

    public Task ResetPasswordAsync(
        string userId,
        string newPasswordHash)
    {
        var update = Builders<User>.Update
            .Set(u => u.PasswordHash, newPasswordHash)
            .Set(u => u.PasswordResetTokenHash, (string?)null)
            .Set(u => u.PasswordResetExpiresAt, (DateTime?)null)
            .Inc(u => u.TokenVersion, 1);

        return _db.Users.UpdateOneAsync(
            u => u.Id == userId,
            update);
    }

    public Task UpdateFaceShapeAsync(string userId, string shape)
    {
        var update = Builders<User>.Update.Set(u => u.FaceShape, shape);

        return _db.Users.UpdateOneAsync(u => u.Id == userId, update);
    }

    public Task UpdateBodyShapeAsync(string userId, string shape)
    {
        var update = Builders<User>.Update.Set(u => u.BodyShape, shape);

        return _db.Users.UpdateOneAsync(u => u.Id == userId, update);
    }

    public Task UpdateSkinUndertoneAsync(string userId, string undertone)
    {
        var update = Builders<User>.Update.Set(
            u => u.SkinUndertone,
            undertone);

        return _db.Users.UpdateOneAsync(u => u.Id == userId, update);
    }

    public async Task SetPendingEmailChangeAsync(
        string userId,
        string pendingEmail,
        string tokenHash,
        DateTime expiresAtUtc)
    {
        var filter = Builders<User>.Filter.Eq(u => u.Id, userId);

        var update = Builders<User>.Update
            .Set(u => u.PendingEmail, pendingEmail)
            .Set(u => u.EmailChangeTokenHash, tokenHash)
            .Set(u => u.EmailChangeTokenExpiresAt, expiresAtUtc);

        await _db.Users.UpdateOneAsync(filter, update);
    }

    public async Task<bool> ConfirmEmailChangeAsync(
        string userId,
        string tokenHash,
        DateTime nowUtc)
    {
        var filter = Builders<User>.Filter.And(
            Builders<User>.Filter.Eq(u => u.Id, userId),
            Builders<User>.Filter.Eq(u => u.EmailChangeTokenHash, tokenHash),
            Builders<User>.Filter.Gt(u => u.EmailChangeTokenExpiresAt, nowUtc),
            Builders<User>.Filter.Ne(u => u.PendingEmail, null)
        );

        var pipeline = new[]
        {
            new BsonDocument("$set", new BsonDocument
            {
                { "Email", "$PendingEmail" },
                {
                    "TokenVersion",
                    new BsonDocument("$add", new BsonArray
                    {
                        new BsonDocument("$ifNull", new BsonArray
                        {
                            "$TokenVersion",
                            0
                        }),
                        1
                    })
                }
            }),
            new BsonDocument("$unset", new BsonArray
            {
                "PendingEmail",
                "EmailChangeTokenHash",
                "EmailChangeTokenExpiresAt"
            })
        };

        var update = Builders<User>.Update.Pipeline(
            PipelineDefinition<User, User>.Create(pipeline));

        var result = await _db.Users.UpdateOneAsync(filter, update);

        return result.ModifiedCount == 1;
    }
}
