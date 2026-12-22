using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Mongo2Go;
using WardrobeApi.Services;

namespace WardrobeApi.Tests.TestHelpers;

// Boots the real ASP.NET Core app (Program.cs) for integration testing,
// but points it at a throwaway in-memory MongoDB instance (via Mongo2Go)
// instead of the real Atlas database, and swaps the real email service for
// a fake one so tests never send real emails or hit Brevo's API.
//
// One MongoDbRunner is shared per test class run; each test still gets a
// clean logical database by using a unique database name per factory
// instance, so tests don't interfere with each other's data.
public class CustomWebApplicationFactory : WebApplicationFactory<Program>
{
    private readonly MongoDbRunner _mongoRunner = MongoDbRunner.Start();
    public readonly string TestDatabaseName = $"WardrobeTestDb_{Guid.NewGuid():N}";
    public readonly FakeEmailService FakeEmailService = new();
    public readonly FakeGeminiService FakeGeminiService = new();
    public bool EnableRateLimiting { get; set; } = false;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureAppConfiguration((context, config) =>
        {
            // Overrides appsettings.json values - added last, so these win.
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["MongoDb:ConnectionString"] = _mongoRunner.ConnectionString,
                ["MongoDb:DatabaseName"] = TestDatabaseName,
                ["Jwt:Key"] = "test-signing-key-not-for-real-use-1234567890",
                ["Jwt:Issuer"] = "WardrobeApi",
                ["Jwt:Audience"] = "WardrobeApiUsers",
                ["RateLimiting:Enabled"] = EnableRateLimiting.ToString(),
                ["Cloudinary:CloudName"] = "avb2kr31",
                ["Cloudinary:ApiKey"] = "test-api-key",
                ["Cloudinary:ApiSecret"] = "test-api-secret",
                ["Gemini:ApiKey"] = "test-gemini-api-key",
                ["EmailSettings:SenderName"] = "WardrobeIQ Test",
                ["EmailSettings:SenderEmail"] = "wardrobeiq-test@example.com",
                ["EmailSettings:BrevoApiKey"] = "test-brevo-api-key",
                ["PublicApi:BaseUrl"] = "https://api.example.test",
            });
        });

        builder.ConfigureServices(services =>
        {
            // Replace the real Brevo-backed email service with the fake -
            // integration tests should never make real network calls out.
            var emailDescriptor = services.SingleOrDefault(
                d => d.ServiceType == typeof(IEmailService));
            if (emailDescriptor != null) services.Remove(emailDescriptor);

            services.AddSingleton<IEmailService>(FakeEmailService);

            // Same idea for Gemini - tests must never call the real AI API.
            var geminiDescriptor = services.SingleOrDefault(
                d => d.ServiceType == typeof(IGeminiService));
            if (geminiDescriptor != null) services.Remove(geminiDescriptor);

            services.AddSingleton<IGeminiService>(FakeGeminiService);
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing) _mongoRunner.Dispose();
    }
}