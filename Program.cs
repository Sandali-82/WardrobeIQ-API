using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Configuration;
using System.Threading.RateLimiting;
using System.Globalization;
using System.Security.Claims;
using System.Net;
using System.Text;
using WardrobeApi.Models;
using WardrobeApi.Repositories;
using WardrobeApi.Services;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);

// --- MongoDB configuration validation ---
builder.Services.AddSingleton<
    IValidateOptions<MongoDbSettings>,
    MongoDbSettingsValidator>();

builder.Services
    .AddOptions<MongoDbSettings>()
    .Bind(builder.Configuration.GetSection("MongoDb"))
    .ValidateOnStart();
builder.Services.AddSingleton<MongoDbContext>();

// --- JWT configuration validation ---
builder.Services.AddSingleton<
    IValidateOptions<JwtSettings>,
    JwtSettingsValidator>();

builder.Services
    .AddOptions<JwtSettings>()
    .Bind(builder.Configuration.GetSection(JwtSettings.SectionName))
    .ValidateOnStart();

// --- JWT service ---
builder.Services.AddSingleton<IJwtService, JwtService>();

// --- Repositories ---
builder.Services.AddScoped<IUserRepository, UserRepository>();
builder.Services.AddScoped<IClothingItemRepository, ClothingItemRepository>();
builder.Services.AddScoped<IOutfitRepository, OutfitRepository>();
builder.Services.AddScoped<IWornLogRepository, WornLogRepository>();

// --- Token version validator ---
builder.Services.AddScoped<ITokenVersionValidator, TokenVersionValidator>();

// --- Gemini configuration validation ---
builder.Services.AddSingleton<
    IValidateOptions<GeminiSettings>,
    GeminiSettingsValidator>();

builder.Services
    .AddOptions<GeminiSettings>()
    .Bind(builder.Configuration.GetSection(GeminiSettings.SectionName))
    .ValidateOnStart();

// --- Gemini service ---
builder.Services.AddHttpClient<IGeminiService, GeminiService>(client =>
{
    client.Timeout = TimeSpan.FromSeconds(180); // 3 minutes - image analysis can be slow
});

// --- Cloudinary configuration validation ---
builder.Services.AddSingleton<
    IValidateOptions<CloudinarySettings>,
    CloudinarySettingsValidator>();

builder.Services
    .AddOptions<CloudinarySettings>()
    .Bind(builder.Configuration.GetSection("Cloudinary"))
    .ValidateOnStart();

builder.Services.AddScoped<CloudinaryImageUrlValidator>();

builder.Services.AddScoped<
    ICloudinarySignatureService,
    CloudinarySignatureService>();

// --- Email configuration validation ---
builder.Services.AddSingleton<
    IValidateOptions<EmailSettings>,
    EmailSettingsValidator>();

builder.Services
    .AddOptions<EmailSettings>()
    .Bind(builder.Configuration.GetSection(EmailSettings.SectionName))
    .ValidateOnStart();

// --- Public API configuration validation ---
builder.Services.AddSingleton<
    IValidateOptions<PublicApiSettings>,
    PublicApiSettingsValidator>();

builder.Services
    .AddOptions<PublicApiSettings>()
    .Bind(builder.Configuration.GetSection(PublicApiSettings.SectionName))
    .ValidateOnStart();

// --- Email service (Brevo HTTP API) ---
builder.Services.AddHttpClient<IEmailService, EmailService>();

// --- Auth ---
builder.Services.AddAuthentication(options =>
{
    options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
})
.AddJwtBearer(options =>
{
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true,
        ValidateAudience = true,
        ValidateLifetime = true,
        ValidateIssuerSigningKey = true,
        ValidIssuer = builder.Configuration["Jwt:Issuer"],
        ValidAudience = builder.Configuration["Jwt:Audience"],
        IssuerSigningKey = new SymmetricSecurityKey(
            Encoding.UTF8.GetBytes(builder.Configuration["Jwt:Key"]!))
    };

    options.Events = new JwtBearerEvents
    {
        OnTokenValidated = async context =>
        {
            var principal = context.Principal;

            var userId =
                principal?.FindFirst("sub")?.Value ??
                principal?.FindFirst(ClaimTypes.NameIdentifier)?.Value;

            var versionClaim = principal?.FindFirst("tv")?.Value;

            // Reject tokens with missing or invalid claims.
            if (string.IsNullOrWhiteSpace(userId) ||
                !int.TryParse(
                    versionClaim,
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out var tokenVersion))
            {
                context.Fail("Invalid authentication token.");
                return;
            }

            try
            {
                var validator = context.HttpContext.RequestServices
                    .GetRequiredService<ITokenVersionValidator>();

                var isValid = await validator.IsValidAsync(
                    userId,
                    tokenVersion);

                if (!isValid)
                {
                    context.Fail("Invalid or expired authentication token.");
                }
            }
            catch (Exception)
            {
                context.Fail("Token validation failed.");
            }
        }
    };
});

builder.Services.AddAuthorization();

// --- Authentication rate limiting ---
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

    options.OnRejected = async (context, cancellationToken) =>
    {
        var response = context.HttpContext.Response;

        response.StatusCode = StatusCodes.Status429TooManyRequests;
        response.ContentType = "application/json";

        if (context.Lease.TryGetMetadata(
            MetadataName.RetryAfter,
            out var retryAfter))
        {
            response.Headers.RetryAfter =
                Math.Ceiling(retryAfter.TotalSeconds)
                    .ToString(CultureInfo.InvariantCulture);
        }

        await response.WriteAsJsonAsync(
            new
            {
                message = "Too many requests. Please try again later."
            },
            cancellationToken: cancellationToken);
    };

    options.AddPolicy("Login", context =>
    CreateIpRateLimitPartition(
        context,
        10,
        TimeSpan.FromMinutes(5)));

    options.AddPolicy("Register", context =>
        CreateIpRateLimitPartition(
            context,
            5,
            TimeSpan.FromHours(1)));

    options.AddPolicy("ForgotPassword", context =>
        CreateIpRateLimitPartition(
            context,
            3,
            TimeSpan.FromMinutes(15)));

    options.AddPolicy("ResendConfirmation", context =>
        CreateIpRateLimitPartition(
            context,
            3,
            TimeSpan.FromMinutes(15)));

    options.AddPolicy("RequestEmailChange", context =>
        CreateIpRateLimitPartition(
            context,
            3,
            TimeSpan.FromHours(1)));

    options.AddPolicy("CloudinaryUploadSignature", context =>
        CreateIpRateLimitPartition(
            context,
            10,
            TimeSpan.FromMinutes(5)));

    options.AddPolicy("GeminiAI", context =>
        CreateUserRateLimitPartition(
            context,
            10,
            TimeSpan.FromMinutes(15)));
});

// --- Global exception handling ---
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddProblemDetails();


builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

// Render terminates HTTPS at its edge proxy and forwards plain HTTP to the
// container. Reading X-Forwarded-Proto makes Request.Scheme report "https",
// so links built from the request (confirmation and password reset emails)
// use https. The container is only reachable through Render's proxy, so the
// default trusted-proxy restriction is lifted.
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedProto;
    options.ForwardLimit = 1;

    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
});

var app = builder.Build();

app.UseExceptionHandler();

// Ensure MongoDB indexes exist before accepting requests.
using (var scope = app.Services.CreateScope())
{
    var mongoDbContext = scope.ServiceProvider
        .GetRequiredService<MongoDbContext>();

    await mongoDbContext.EnsureEmailIndexesAsync();
}

app.UseForwardedHeaders();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

// Render terminates HTTPS at its own edge proxy and forwards plain HTTP
// to the container, so forcing a redirect inside the container would
// fight that setup. Only redirect when actually running locally in dev
// (where Kestrel serves HTTPS directly).
if (app.Environment.IsDevelopment())
{
    app.UseHttpsRedirection();
}

app.UseRouting();
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();
app.MapControllers();

// A plain landing page so opening the API's address in a browser shows what
// it is instead of a 404. It has no forms and does not ask for any input.
app.MapGet("/", () => Results.Content(
    """
    <!DOCTYPE html>
    <html lang="en">
    <head>
      <meta charset="utf-8">
      <meta name="viewport" content="width=device-width, initial-scale=1">
      <title>WardrobeIQ API</title>
    </head>
    <body style="font-family: sans-serif; max-width: 480px; margin: 48px auto; padding: 0 16px;">
      <h1>WardrobeIQ API</h1>
      <p>This is the backend service for the WardrobeIQ mobile app, a virtual wardrobe
         and outfit planner. It has no web interface; please use the mobile app.</p>
    </body>
    </html>
    """,
    "text/html"));
static string GetClientIpAddress(HttpContext context)
{
    if (!context.Request.Headers.TryGetValue(
            "CF-Connecting-IP", out var values) ||
        values.Count != 1)
    {
        return "unknown";
    }

    var value = values[0]?.Trim();

    return IPAddress.TryParse(value, out var address)
        ? address.ToString()
        : "unknown";
}

static RateLimitPartition<string> CreateIpRateLimitPartition(
    HttpContext context,
    int permitLimit,
    TimeSpan window)
{
    var enabled = context.RequestServices
        .GetRequiredService<IConfiguration>()
        .GetValue("RateLimiting:Enabled", true);

    if (!enabled)
        return RateLimitPartition.GetNoLimiter(
            "rate-limits-disabled");

    var ipAddress = GetClientIpAddress(context);

    return RateLimitPartition.GetFixedWindowLimiter(
        ipAddress,
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = permitLimit,
            Window = window,
            QueueLimit = 0,
            AutoReplenishment = true
        });
}

static RateLimitPartition<string> CreateUserRateLimitPartition(
    HttpContext context,
    int permitLimit,
    TimeSpan window)
{
    var enabled = context.RequestServices
        .GetRequiredService<IConfiguration>()
        .GetValue("RateLimiting:Enabled", true);

    if (!enabled)
        return RateLimitPartition.GetNoLimiter("rate-limits-disabled");

    var userId =
        context.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value
        ?? context.User.FindFirst("sub")?.Value;

    var partitionKey = !string.IsNullOrWhiteSpace(userId)
        ? $"user:{userId}"
        : $"ip:{GetClientIpAddress(context)}";

    return RateLimitPartition.GetFixedWindowLimiter(
        partitionKey,
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = permitLimit,
            Window = window,
            QueueLimit = 0,
            AutoReplenishment = true
        });
}

app.Run();

// Makes the implicit Program class from top-level statements accessible
// to WebApplicationFactory<Program> in the test project.
public partial class Program { }