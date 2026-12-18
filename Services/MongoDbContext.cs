
using Microsoft.Extensions.Options;
using MongoDB.Driver;
using WardrobeApi.Models;

namespace WardrobeApi.Services;

// Single place that knows about collection names, so controllers/services
// never hardcode collection names.
public class MongoDbContext
{
    private readonly IMongoDatabase _database;

    public MongoDbContext(IOptions<MongoDbSettings> settings)
    {
        var client = new MongoClient(settings.Value.ConnectionString);
        _database = client.GetDatabase(settings.Value.DatabaseName);
    }

    public IMongoCollection<User> Users =>
        _database.GetCollection<User>("users");

    public IMongoCollection<ClothingItem> ClothingItems =>
        _database.GetCollection<ClothingItem>("clothingItems");

    public IMongoCollection<Outfit> Outfits =>
        _database.GetCollection<Outfit>("outfits");

    public IMongoCollection<WornLog> WornLogs =>
        _database.GetCollection<WornLog>("wornLogs");

    public async Task EnsureEmailIndexesAsync()
    {
        var keys = Builders<User>.IndexKeys
            .Ascending(user => user.Email);

        var options = new CreateIndexOptions
        {
            Name = "Email_CaseInsensitive_Unique",
            Unique = true,
            Collation = new Collation(
                "en",
                strength: CollationStrength.Secondary)
        };

        var indexModel = new CreateIndexModel<User>(keys, options);

        await Users.Indexes.CreateOneAsync(indexModel);
    }
}
