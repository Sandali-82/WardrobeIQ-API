using MongoDB.Driver;
using WardrobeApi.Models;
using WardrobeApi.Services;

namespace WardrobeApi.Repositories;

public class WornLogRepository : IWornLogRepository
{
    private readonly MongoDbContext _db;

    public WornLogRepository(MongoDbContext db)
    {
        _db = db;
    }

    public async Task<List<WornLog>> GetRangeForUserAsync(
    string userId,
    DateTime? from,
    DateTime? to)
    {
        var filterBuilder = Builders<WornLog>.Filter;

        var filter = filterBuilder.Eq(w => w.UserId, userId);

        if (from.HasValue)
        {
            var fromUtc = DateTime.SpecifyKind(
                from.Value.Date,
                DateTimeKind.Utc);

            filter &= filterBuilder.Gte(
                w => w.DateWorn,
                fromUtc);
        }

        if (to.HasValue)
        {
            // Include the entire 'to' date.
            var toExclusiveUtc = DateTime.SpecifyKind(
                to.Value.Date.AddDays(1),
                DateTimeKind.Utc);

            filter &= filterBuilder.Lt(
                w => w.DateWorn,
                toExclusiveUtc);
        }

        return await _db.WornLogs
            .Find(filter)
            .SortBy(w => w.DateWorn)
            .ToListAsync();
    }

    public Task<Outfit?> GetOwnedOutfitAsync(string outfitId, string userId) =>
        _db.Outfits.Find(o => o.Id == outfitId && o.UserId == userId).FirstOrDefaultAsync()!;

    public Task<WornLog?> GetByUserAndDateAsync(string userId, DateTime dateOnly) =>
        _db.WornLogs.Find(w => w.UserId == userId && w.DateWorn == dateOnly).FirstOrDefaultAsync()!;

    public Task UpdateOutfitForExistingLogAsync(string logId, string userId, string newOutfitId)
    {
        var update = Builders<WornLog>.Update.Set(w => w.OutfitId, newOutfitId);
        return _db.WornLogs.UpdateOneAsync(w => w.Id == logId && w.UserId == userId, update);
    }

    public async Task<WornLog> CreateAsync(WornLog log)
    {
        await _db.WornLogs.InsertOneAsync(log);
        return log;
    }

    public async Task<bool> DeleteAsync(string id, string userId)
    {
        var result = await _db.WornLogs.DeleteOneAsync(w => w.Id == id && w.UserId == userId);
        return result.DeletedCount > 0;
    }

    public async Task<Dictionary<string, string>> GetOutfitNamesByIdAsync(List<string> outfitIds, string userId)
    {
        var outfits = await _db.Outfits
            .Find(o => outfitIds.Contains(o.Id) && o.UserId == userId)
            .ToListAsync();
        return outfits.ToDictionary(o => o.Id, o => o.Name);
    }
}
