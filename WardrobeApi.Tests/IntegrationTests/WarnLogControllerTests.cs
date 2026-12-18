
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MongoDB.Bson;
using MongoDB.Driver;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using WardrobeApi.Models;
using WardrobeApi.Services;
using WardrobeApi.Tests.TestHelpers;

namespace WardrobeApi.Tests.IntegrationTests;

public class WornLogControllerTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly HttpClient _client;
    private readonly CustomWebApplicationFactory _factory;
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    public WornLogControllerTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    private async Task AuthenticateAsync()
    {
        var (token, _) = await AuthTestHelper.RegisterAndLoginAsync(_client, _factory);
        AuthTestHelper.UseToken(_client, token);
    }

    private async Task<string> CreateOwnedOutfitAsync(string outfitName = "Test Outfit")
    {
        var itemResponse = await _client.PostAsJsonAsync("/api/clothingitem", new
        {
            name = "Item",
            imageUrl = "https://example.com/x.jpg",
            category = "top",
            color = "black"
        });
        var item = await itemResponse.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        var itemId = item.GetProperty("id").GetString();

        var outfitResponse = await _client.PostAsJsonAsync("/api/outfit",
            new { name = outfitName, itemIds = new[] { itemId } });
        var outfit = await outfitResponse.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        return outfit.GetProperty("id").GetString()!;
    }

    [Fact]
    public async Task Create_WithOwnedOutfit_ReturnsOkWithResolvedOutfitName()
    {
        await AuthenticateAsync();
        var outfitId = await CreateOwnedOutfitAsync("Beach Day");
        var date = DateTime.UtcNow.Date.ToString("yyyy-MM-dd");

        var response = await _client.PostAsJsonAsync("/api/wornlog", new { outfitId, dateWorn = date });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        body.GetProperty("outfitName").GetString().Should().Be("Beach Day");
    }

    [Fact]
    public async Task Create_WithAnotherUsersOutfit_ReturnsBadRequest()
    {
        await AuthenticateAsync();
        var outfitId = await CreateOwnedOutfitAsync();

        var (tokenB, _) = await AuthTestHelper.RegisterAndLoginAsync(_client, _factory);
        AuthTestHelper.UseToken(_client, tokenB);

        var date = DateTime.UtcNow.Date.ToString("yyyy-MM-dd");
        var response = await _client.PostAsJsonAsync("/api/wornlog", new { outfitId, dateWorn = date });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Create_SameDateTwice_OverwritesInsteadOfDuplicating()
    {
        await AuthenticateAsync();
        var outfitA = await CreateOwnedOutfitAsync("Outfit A");
        var outfitB = await CreateOwnedOutfitAsync("Outfit B");
        var date = DateTime.UtcNow.Date.ToString("yyyy-MM-dd");

        await _client.PostAsJsonAsync("/api/wornlog", new { outfitId = outfitA, dateWorn = date });
        await _client.PostAsJsonAsync("/api/wornlog", new { outfitId = outfitB, dateWorn = date });

        var response = await _client.GetAsync($"/api/wornlog?from={date}&to={date}");
        var logs = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);

        // Same day logged twice should overwrite, not create a second entry.
        logs.GetArrayLength().Should().Be(1);
        logs[0].GetProperty("outfitName").GetString().Should().Be("Outfit B");
    }

    [Fact]
    public async Task GetRange_OnlyReturnsLogsWithinDateRangeAndForCurrentUser()
    {
        await AuthenticateAsync();
        var outfitId = await CreateOwnedOutfitAsync();

        var inRangeDate = new DateTime(2026, 6, 15).ToString("yyyy-MM-dd");
        var outOfRangeDate = new DateTime(2026, 7, 1).ToString("yyyy-MM-dd");
        await _client.PostAsJsonAsync("/api/wornlog", new { outfitId, dateWorn = inRangeDate });
        await _client.PostAsJsonAsync("/api/wornlog", new { outfitId, dateWorn = outOfRangeDate });

        var response = await _client.GetAsync("/api/wornlog?from=2026-06-01&to=2026-06-30");
        var logs = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);

        logs.GetArrayLength().Should().Be(1);
    }

    [Fact]
    public async Task Delete_OwnLog_ReturnsNoContent()
    {
        await AuthenticateAsync();
        var outfitId = await CreateOwnedOutfitAsync();
        var date = DateTime.UtcNow.Date.ToString("yyyy-MM-dd");
        var createResponse = await _client.PostAsJsonAsync("/api/wornlog", new { outfitId, dateWorn = date });
        var created = await createResponse.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        var logId = created.GetProperty("id").GetString();

        var deleteResponse = await _client.DeleteAsync($"/api/wornlog/{logId}");

        deleteResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Delete_AnotherUsersLog_ReturnsNotFound()
    {
        await AuthenticateAsync();
        var outfitId = await CreateOwnedOutfitAsync();
        var date = DateTime.UtcNow.Date.ToString("yyyy-MM-dd");
        var createResponse = await _client.PostAsJsonAsync("/api/wornlog", new { outfitId, dateWorn = date });
        var created = await createResponse.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        var logId = created.GetProperty("id").GetString();

        var (tokenB, _) = await AuthTestHelper.RegisterAndLoginAsync(_client, _factory);
        AuthTestHelper.UseToken(_client, tokenB);

        var deleteResponse = await _client.DeleteAsync($"/api/wornlog/{logId}");

        deleteResponse.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task GetRange_WhenReferencedOutfitNoLongerExists_ReturnsDeletedOutfitPlaceholder()
    {
        // The normal Outfit delete endpoint cascades to remove worn logs too
        // (tested in OutfitControllerTests), so the "(deleted outfit)"
        // fallback in WornLogController is defensive code that isn't
        // reachable through the app's own API - it only matters if data
        // becomes orphaned some other way (manual DB edit, migration bug,
        // etc). To actually exercise that branch, we bypass the API and
        // delete the outfit directly at the data layer, simulating exactly
        // that kind of orphaned state.
        await AuthenticateAsync();
        var outfitId = await CreateOwnedOutfitAsync("Soon Deleted");
        var date = DateTime.UtcNow.Date.ToString("yyyy-MM-dd");
        await _client.PostAsJsonAsync("/api/wornlog", new { outfitId, dateWorn = date });

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MongoDbContext>();
            await db.Outfits.DeleteOneAsync(o => o.Id == outfitId);
        }

        var response = await _client.GetAsync($"/api/wornlog?from={date}&to={date}");
        var logs = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);

        logs.GetArrayLength().Should().Be(1);
        logs[0].GetProperty("outfitName").GetString().Should().Be("(deleted outfit)");
    }

    [Fact]
    public async Task GetRange_WhenAnotherUsersOutfitIsReferenced_ReturnsDeletedOutfitPlaceholder()
    {
        // Arrange - UserA creates an outfit
        var (tokenA, _) = await AuthTestHelper.RegisterAndLoginAsync(_client, _factory);
        AuthTestHelper.UseToken(_client, tokenA);

        const string actualOutfitName = "UserA Private Outfit";
        var outfitId = await CreateOwnedOutfitAsync(actualOutfitName);

        // Authenticate as UserB
        var (tokenB, _) = await AuthTestHelper.RegisterAndLoginAsync(_client, _factory);
        AuthTestHelper.UseToken(_client, tokenB);

        var date = DateTime.UtcNow.Date;

        // Create a temporary WornLog through the API
        // to obtain UserB's actual UserId.
        var tempDate = date.AddDays(-1).ToString("yyyy-MM-dd");

        var tempResponse = await _client.PostAsJsonAsync(
            "/api/wornlog",
            new { outfitId = await CreateOwnedOutfitAsync("UserB Outfit"), dateWorn = tempDate });

        tempResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        var tempBody = await tempResponse.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);
        var tempLogId = tempBody.GetProperty("id").GetString();

        string userBId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MongoDbContext>();

            var tempLog = await db.WornLogs
                .Find(w => w.Id == tempLogId)
                .FirstOrDefaultAsync();

            tempLog.Should().NotBeNull();
            userBId = tempLog!.UserId;

            // Remove the temporary log.
            await db.WornLogs.DeleteOneAsync(w => w.Id == tempLogId);

            // Directly insert a malicious/inconsistent WornLog.
            // UserB's log references UserA's outfit.
            await db.WornLogs.InsertOneAsync(new WornLog
            {
                Id = ObjectId.GenerateNewId().ToString(),
                UserId = userBId,
                OutfitId = outfitId,
                DateWorn = date
            });

            var insertedLog = await db.WornLogs
                .Find(w => w.UserId == userBId && w.OutfitId == outfitId)
                .FirstOrDefaultAsync();

            insertedLog.Should().NotBeNull(
                "the cross-user WornLog must be inserted successfully");
        }

        // Act - UserB requests their worn logs.
        // UserB requests their worn logs for the specific date.
        var response = await _client.GetAsync(
            $"/api/wornlog?from={date:yyyy-MM-dd}&to={date:yyyy-MM-dd}");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var responseContent = await response.Content.ReadAsStringAsync();
        var logs = JsonSerializer.Deserialize<JsonElement>(responseContent, JsonOptions);

        logs.GetArrayLength().Should().Be(
            1,
            $"Actual API response: {responseContent}"
        );

        var returnedOutfitName = logs[0].GetProperty("outfitName").GetString();

        returnedOutfitName.Should().Be("(deleted outfit)");

        // UserA's actual outfit name must never be exposed.
        responseContent.Should().NotContain(actualOutfitName);
    }
}
