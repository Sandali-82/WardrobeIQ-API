using Microsoft.Extensions.Options;
using MongoDB.Driver;
using WardrobeApi.Models;

namespace WardrobeApi.Services;

public sealed class MongoDbSettingsValidator
    : IValidateOptions<MongoDbSettings>
{
    public ValidateOptionsResult Validate(
        string? name,
        MongoDbSettings settings)
    {
        var failures = new List<string>();

        if (string.IsNullOrWhiteSpace(settings.ConnectionString))
        {
            failures.Add("MongoDb:ConnectionString is required.");
        }
        else
        {
            try
            {
                _ = MongoUrl.Create(settings.ConnectionString);
            }
            catch (Exception)
            {
                failures.Add(
                    "MongoDb:ConnectionString must be a valid MongoDB connection string.");
            }
        }

        if (string.IsNullOrWhiteSpace(settings.DatabaseName))
        {
            failures.Add("MongoDb:DatabaseName is required.");
        }

        return failures.Count > 0
            ? ValidateOptionsResult.Fail(failures)
            : ValidateOptionsResult.Success;
    }
}