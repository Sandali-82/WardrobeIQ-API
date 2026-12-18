using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using System.Globalization;
using System.Security.Claims;
using System.Text;
using WardrobeApi.Models;
using WardrobeApi.Repositories;
using WardrobeApi.Services;

var builder = WebApplication.CreateBuilder(args);

// --- MongoDB ---
builder.Services.Configure<MongoDbSettings>(builder.Configuration.GetSection("MongoDb"));
builder.Services.AddSingleton<MongoDbContext>();

// --- JWT service ---
builder.Services.AddSingleton<IJwtService, JwtService>();

// --- Repositories ---
builder.Services.AddScoped<IUserRepository, UserRepository>();
builder.Services.AddScoped<IClothingItemRepository, ClothingItemRepository>();
builder.Services.AddScoped<IOutfitRepository, OutfitRepository>();
builder.Services.AddScoped<IWornLogRepository, WornLogRepository>();

// --- Token version validator ---
builder.Services.AddScoped<ITokenVersionValidator, TokenVersionValidator>();

// --- Gemini service ---
builder.Services.AddHttpClient<IGeminiService, GeminiService>(client =>
{
    client.Timeout = TimeSpan.FromSeconds(180); // 3 minutes - image analysis can be slow
});

//---Email service (Brevo HTTP API)---
builder.Services.AddHttpClient<IEmailService, EmailService>();

// --- Auth ---
var jwtKey = builder.Configuration["Jwt:Key"]!;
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

// --- CORS (Angular dev server) ---
builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowAll", policy =>
    {
        policy.AllowAnyOrigin()
              .AllowAnyHeader()
              .AllowAnyMethod();
    });
});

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
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownNetworks.Clear();
    options.KnownProxies.Clear();
});

var app = builder.Build();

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

app.UseCors("AllowAll");
app.UseAuthentication();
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

app.Run();

// Makes the implicit Program class from top-level statements accessible
// to WebApplicationFactory<Program> in the test project.
public partial class Program { }