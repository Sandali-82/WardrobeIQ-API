using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Logging;
using MongoDB.Driver;
using WardrobeApi.DTOs;
using WardrobeApi.Models;
using WardrobeApi.Repositories;
using WardrobeApi.Services;
using Microsoft.Extensions.Options;

namespace WardrobeApi.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AuthController : ControllerBase
{
    private readonly IUserRepository _users;
    private readonly IJwtService _jwt;
    private readonly IEmailService _emailService;

    private readonly string _publicApiBaseUrl;

    private readonly ILogger<AuthController> _logger;

    public AuthController(
    IUserRepository users,
    IJwtService jwt,
    IEmailService emailService,
    IOptions<PublicApiSettings> publicApiOptions,
    ILogger<AuthController> logger)
    {
        _users = users;
        _jwt = jwt;
        _emailService = emailService;
        _publicApiBaseUrl = publicApiOptions.Value.BaseUrl.TrimEnd('/');
        _logger = logger;
    }

    private string CurrentUserId =>
        User.FindFirstValue(ClaimTypes.NameIdentifier) ??
        User.FindFirstValue("sub")!;

    private static readonly TimeSpan EmailConfirmationTokenLifetime =
    TimeSpan.FromMinutes(30);

    private static readonly TimeSpan EmailConfirmationResendCooldown =
        TimeSpan.FromMinutes(1);

    [EnableRateLimiting("Register")]
    [HttpPost("register")]
    public async Task<IActionResult> Register(RegisterRequest request)
    {
        var normalizedEmail = request.Email.Trim();

        var existing = await _users.GetByEmailAsync(normalizedEmail);

        if (existing != null)
            return Conflict(new
            {
                message = "An account with this email already exists."
            });

        var now = DateTime.UtcNow;
        var confirmationToken = PasswordResetToken.Generate();

        var user = new User
        {
            Id = MongoDB.Bson.ObjectId.GenerateNewId().ToString(),
            Name = request.Name,
            Email = normalizedEmail,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.Password),
            EmailConfirmed = false,

            EmailConfirmationTokenHash =
                PasswordResetToken.Hash(confirmationToken),

            EmailConfirmationTokenExpiresAt =
                now.Add(EmailConfirmationTokenLifetime),

            EmailConfirmationLastSentAt = now
        };

        await _users.CreateAsync(user);

        var confirmLink =
            $"{_publicApiBaseUrl}/api/auth/confirm-email" +
            $"?userId={Uri.EscapeDataString(user.Id)}" +
            $"&token={Uri.EscapeDataString(confirmationToken)}";

        try
        {
            await _emailService.SendConfirmationEmailAsync(
                user.Email,
                confirmLink);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(
                "Confirmation email could not be sent. Exception type: {ExceptionType}",
                ex.GetType().Name);
        }

        return Ok(new
        {
            message = "Registration successful. Please check your email to confirm your account."
        });
    }

    [HttpGet("confirm-email")]
    public async Task<IActionResult> ConfirmEmail(
    [FromQuery] string userId,
    [FromQuery] string token)
    {
        var now = DateTime.UtcNow;

        var confirmedUser = await _users.ConfirmEmailAsync(
            userId,
            PasswordResetToken.Hash(token),
            now);

        if (confirmedUser == null)
        {
            return Content(BuildResultHtml(
                false,
                "Link invalid or expired",
                "This confirmation link is invalid, expired, or has already been used. Please request a new confirmation link."
            ), "text/html");
        }

        var jwtToken = _jwt.GenerateToken(confirmedUser);

        var appLink =
            $"wardrobeiq://login-success?token={Uri.EscapeDataString(jwtToken)}" +
            $"&name={Uri.EscapeDataString(confirmedUser.Name)}" +
            $"&email={Uri.EscapeDataString(confirmedUser.Email)}";

        return Content(BuildResultHtml(
            true,
            "Email confirmed!",
            "Redirecting you to WardrobeIQ...",
            appLink
        ), "text/html");
    }

    [EnableRateLimiting("ResendConfirmation")]
    [HttpPost("resend-confirmation")]
    public async Task<IActionResult> ResendConfirmationEmail(
    ResendEmailConfirmationRequest request)
    {
        const string genericMessage =
            "If an unconfirmed account with that email exists, a confirmation link has been sent.";

        if (string.IsNullOrWhiteSpace(request.Email))
            return Ok(new { message = genericMessage });

        var user = await _users.GetByEmailAsync(request.Email.Trim());

        if (user == null || user.EmailConfirmed)
            return Ok(new { message = genericMessage });

        var now = DateTime.UtcNow;
        var token = PasswordResetToken.Generate();

        var issued = await _users.TrySetEmailConfirmationTokenAsync(
            user.Id,
            PasswordResetToken.Hash(token),
            now.Add(EmailConfirmationTokenLifetime),
            now,
            now.Subtract(EmailConfirmationResendCooldown));

        if (!issued)
            return Ok(new { message = genericMessage });

        var confirmLink =
            $"{_publicApiBaseUrl}/api/auth/confirm-email" +
            $"?userId={Uri.EscapeDataString(user.Id)}" +
            $"&token={Uri.EscapeDataString(token)}";

        try
        {
            await _emailService.SendConfirmationEmailAsync(
                user.Email,
                confirmLink);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(
                "Confirmation email resend failed. Exception type: {ExceptionType}",
                ex.GetType().Name);
        }

        return Ok(new { message = genericMessage });
    }

    private static string BuildResultHtml(
        bool success,
        string heading,
        string message,
        string? appLink = null)
    {
        var redirectScript = appLink != null
            ? $"<script>window.location.href = '{appLink}';</script>"
            : "";

        var button = appLink != null
            ? $"<a href='{appLink}' style='display:inline-block;margin-top:20px;padding:12px 24px;" +
              "background:#D4AF6A;color:#1A1418;text-decoration:none;border-radius:8px;font-weight:bold;" +
              $"font-family:sans-serif;'>Open WardrobeIQ</a>"
            : "";

        var color = success ? "#D4AF6A" : "#C4645B";

        return $@"
            <html>
            <head>
                <meta name='viewport' content='width=device-width, initial-scale=1'>
            </head>
            <body style='font-family:sans-serif;background:#1A1418;color:#F5EFE8;
                         display:flex;flex-direction:column;align-items:center;
                         justify-content:center;height:100vh;margin:0;
                         text-align:center;padding:20px;'>
                <h2 style='color:{color};'>{heading}</h2>
                <p>{message}</p>
                {button}
                {redirectScript}
            </body>
            </html>";
    }

    [EnableRateLimiting("Login")]
    [HttpPost("login")]
    public async Task<ActionResult<AuthResponse>> Login(LoginRequest request)
    {
        var user = await _users.GetByEmailAsync(request.Email);

        if (user == null ||
            !BCrypt.Net.BCrypt.Verify(request.Password, user.PasswordHash))
        {
            return Unauthorized(new
            {
                message = "Invalid email or password."
            });
        }

        if (!user.EmailConfirmed)
            return Unauthorized(new
            {
                message = "Please confirm your email before logging in."
            });

        var token = _jwt.GenerateToken(user);

        return Ok(new AuthResponse(
            token,
            user.Id,
            user.Name,
            user.Email));
    }

    // ---------- Forgot / reset password ----------

    private static readonly TimeSpan PasswordResetLifetime =
        TimeSpan.FromMinutes(30);

    private static readonly TimeSpan PasswordResetCooldown =
        TimeSpan.FromMinutes(1);

    [EnableRateLimiting("ForgotPassword")]
    [HttpPost("forgot-password")]
    public async Task<IActionResult> ForgotPassword(
        ForgotPasswordRequest request)
    {
        const string genericMessage =
            "If an account with that email exists, a password reset link has been sent.";

        if (string.IsNullOrWhiteSpace(request.Email))
            return BadRequest(new { message = "Email is required." });

        var user = await _users.GetByEmailAsync(request.Email.Trim());

        if (user == null || !user.EmailConfirmed)
            return Ok(new { message = genericMessage });

        if (user.PasswordResetExpiresAt.HasValue)
        {
            var issuedAt =
                user.PasswordResetExpiresAt.Value - PasswordResetLifetime;

            if (issuedAt > DateTime.UtcNow - PasswordResetCooldown)
                return Ok(new { message = genericMessage });
        }

        var token = PasswordResetToken.Generate();

        await _users.SetPasswordResetTokenAsync(
            user.Id,
            PasswordResetToken.Hash(token),
            DateTime.UtcNow.Add(PasswordResetLifetime));

        var resetLink =
            $"{_publicApiBaseUrl}/api/auth/reset-password-redirect" +
            $"?email={Uri.EscapeDataString(user.Email)}" +
            $"&token={Uri.EscapeDataString(token)}";

        try
        {
            await _emailService.SendPasswordResetEmailAsync(
                user.Email,
                resetLink);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(
                "Password reset email could not be sent. Exception type: {ExceptionType}",
                ex.GetType().Name);
        }

        return Ok(new { message = genericMessage });
    }

    [HttpGet("reset-password-redirect")]
    public async Task<IActionResult> ResetPasswordRedirect(
        [FromQuery] string? email,
        [FromQuery] string? token)
    {
        const string invalidHeading = "Link invalid or expired";
        const string invalidMessage =
            "This password reset link is no longer valid. Please request a new one.";

        if (string.IsNullOrWhiteSpace(email) ||
            string.IsNullOrWhiteSpace(token))
        {
            return Content(BuildResultHtml(
                false,
                invalidHeading,
                invalidMessage
            ), "text/html");
        }

        var user = await _users.GetByEmailAsync(email.Trim());

        if (user == null ||
            user.PasswordResetExpiresAt == null ||
            user.PasswordResetExpiresAt < DateTime.UtcNow ||
            !PasswordResetToken.Matches(
                token,
                user.PasswordResetTokenHash))
        {
            return Content(BuildResultHtml(
                false,
                invalidHeading,
                invalidMessage
            ), "text/html");
        }

        var appLink =
            $"wardrobeiq://reset-password?email={Uri.EscapeDataString(email)}" +
            $"&token={Uri.EscapeDataString(token)}";

        return Content(BuildResultHtml(
            true,
            "Reset your password",
            "Opening WardrobeIQ...",
            appLink
        ), "text/html");
    }

    [HttpPost("reset-password")]
    public async Task<IActionResult> ResetPassword(
        ResetPasswordRequest request)
    {
        const string invalidMessage =
            "This password reset link is invalid or has expired.";

        if (string.IsNullOrWhiteSpace(request.NewPassword) ||
            request.NewPassword.Length < 6)
        {
            return BadRequest(new
            {
                message = "New password must be at least 6 characters."
            });
        }

        if (string.IsNullOrWhiteSpace(request.Email) ||
            string.IsNullOrWhiteSpace(request.Token))
        {
            return BadRequest(new { message = invalidMessage });
        }

        var user = await _users.GetByEmailAsync(request.Email.Trim());

        if (user == null ||
            user.PasswordResetExpiresAt == null ||
            user.PasswordResetExpiresAt < DateTime.UtcNow ||
            !PasswordResetToken.Matches(
                request.Token,
                user.PasswordResetTokenHash))
        {
            return BadRequest(new { message = invalidMessage });
        }

        await _users.ResetPasswordAsync(
            user.Id,
            BCrypt.Net.BCrypt.HashPassword(request.NewPassword));

        return NoContent();
    }

    // ---------- Profile edit ----------

    [Authorize]
    [HttpPatch("profile")]
    public async Task<ActionResult<UpdateProfileResponse>> UpdateProfile(
        UpdateProfileRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Name) &&
            string.IsNullOrWhiteSpace(request.Email))
        {
            return BadRequest(new
            {
                message = "Provide at least a name or email to update."
            });
        }

        var user = await _users.GetByIdAsync(CurrentUserId);

        if (user == null)
            return NotFound();

        if (!string.IsNullOrWhiteSpace(request.Email) &&
            !string.Equals(
                request.Email.Trim(),
                user.Email,
                StringComparison.OrdinalIgnoreCase))
        {
            var inUse = await _users.EmailInUseByAnotherUserAsync(
                request.Email.Trim(),
                CurrentUserId);

            if (inUse)
            {
                return Conflict(new
                {
                    message = "That email is already in use by another account."
                });
            }

            return BadRequest(new
            {
                message = "Email changes require verification. Use the request-email-change endpoint."
            });
        }

        if (string.IsNullOrWhiteSpace(request.Name))
        {
            return BadRequest(new
            {
                message = "No profile changes provided."
            });
        }

        await _users.UpdateProfileAsync(
            CurrentUserId,
            request.Name,
            null);

        return Ok(new UpdateProfileResponse(
            request.Name,
            user.Email));
    }

    // ---------- Email change verification ----------

    private static readonly TimeSpan EmailChangeTokenLifetime =
        TimeSpan.FromMinutes(30);

    [Authorize]
    [EnableRateLimiting("RequestEmailChange")]
    [HttpPost("request-email-change")]
    public async Task<IActionResult> RequestEmailChange(
        RequestEmailChangeRequest request)
    {
        var user = await _users.GetByIdAsync(CurrentUserId);

        if (user == null)
            return NotFound();

        if (!BCrypt.Net.BCrypt.Verify(
            request.CurrentPassword,
            user.PasswordHash))
        {
            return BadRequest(new
            {
                message = "Current password is incorrect."
            });
        }

        var newEmail = request.NewEmail.Trim();

        if (string.Equals(
            newEmail,
            user.Email,
            StringComparison.OrdinalIgnoreCase))
        {
            return BadRequest(new
            {
                message = "This is already your current email address."
            });
        }

        var inUse = await _users.EmailInUseByAnotherUserAsync(
            newEmail,
            CurrentUserId);

        if (inUse)
        {
            return Conflict(new
            {
                message = "That email is already in use by another account."
            });
        }

        var token = PasswordResetToken.Generate();
        var now = DateTime.UtcNow;

        await _users.SetPendingEmailChangeAsync(
            CurrentUserId,
            newEmail,
            PasswordResetToken.Hash(token),
            now.Add(EmailChangeTokenLifetime));

        var confirmLink =
            $"{_publicApiBaseUrl}/api/auth/confirm-email-change" +
            $"?userId={Uri.EscapeDataString(user.Id)}" +
            $"&token={Uri.EscapeDataString(token)}";

        try
        {
            await _emailService.SendEmailChangeConfirmationAsync(
                newEmail,
                confirmLink);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(
                "Email change confirmation could not be sent. Exception type: {ExceptionType}",
                ex.GetType().Name);

            return StatusCode(500, new
            {
                message = "Could not send the confirmation email. Please try again."
            });
        }

        return Ok(new
        {
            message = "A confirmation link has been sent to your new email address."
        });
    }

    // GET: Display a confirmation page.
    // The email is NOT changed by a GET request.
    [HttpGet("confirm-email-change")]
    public async Task<IActionResult> ConfirmEmailChangePage(
        [FromQuery] string? userId,
        [FromQuery] string? token)
    {
        const string invalidMessage =
            "This email change link is invalid or has expired.";

        if (string.IsNullOrWhiteSpace(userId) ||
            string.IsNullOrWhiteSpace(token))
        {
            return Content(BuildResultHtml(
                false,
                "Link invalid or expired",
                invalidMessage
            ), "text/html");
        }

        var user = await _users.GetByIdAsync(userId);
        var nowUtc = DateTime.UtcNow;

        if (user == null ||
            string.IsNullOrWhiteSpace(user.PendingEmail) ||
            user.EmailChangeTokenExpiresAt == null ||
            user.EmailChangeTokenExpiresAt <= nowUtc ||
            !PasswordResetToken.Matches(
                token,
                user.EmailChangeTokenHash))
        {
            return Content(BuildResultHtml(
                false,
                "Link invalid or expired",
                invalidMessage
            ), "text/html");
        }

        var safeUserId = HtmlEncoder.Default.Encode(userId);
        var safeToken = HtmlEncoder.Default.Encode(token);

        var html = $@"
            <html>
            <head>
                <meta name='viewport' content='width=device-width, initial-scale=1'>
            </head>
            <body style='font-family:sans-serif;background:#1A1418;color:#F5EFE8;
                         display:flex;flex-direction:column;align-items:center;
                         justify-content:center;height:100vh;text-align:center;'>
                <h2 style='color:#D4AF6A;'>Confirm Email Change</h2>
                <p>Click below to confirm your new WardrobeIQ email address.</p>

                <form method='post' action='/api/auth/confirm-email-change'>
                    <input type='hidden' name='userId' value='{safeUserId}' />
                    <input type='hidden' name='token' value='{safeToken}' />

                    <button type='submit'
                        style='padding:12px 24px;background:#D4AF6A;
                               color:#1A1418;border:0;border-radius:8px;
                               font-weight:bold;cursor:pointer;'>
                        Confirm Email Change
                    </button>
                </form>
            </body>
            </html>";

        return Content(html, "text/html");
    }

    // POST: Perform the actual email change.
    [HttpPost("confirm-email-change")]
    public async Task<IActionResult> ConfirmEmailChange(
        [FromForm] string? userId,
        [FromForm] string? token)
    {
        const string invalidMessage =
            "This email change link is invalid or has expired.";

        if (string.IsNullOrWhiteSpace(userId) ||
            string.IsNullOrWhiteSpace(token))
        {
            return Content(BuildResultHtml(
                false,
                "Link invalid or expired",
                invalidMessage
            ), "text/html");
        }

        var user = await _users.GetByIdAsync(userId);
        var nowUtc = DateTime.UtcNow;

        if (user == null ||
            string.IsNullOrWhiteSpace(user.PendingEmail) ||
            user.EmailChangeTokenExpiresAt == null ||
            user.EmailChangeTokenExpiresAt <= nowUtc ||
            !PasswordResetToken.Matches(
                token,
                user.EmailChangeTokenHash))
        {
            return Content(BuildResultHtml(
                false,
                "Link invalid or expired",
                invalidMessage
            ), "text/html");
        }

        // Check again at confirmation time.
        var inUse = await _users.EmailInUseByAnotherUserAsync(
            user.PendingEmail,
            userId);

        if (inUse)
        {
            return Content(BuildResultHtml(
                false,
                "Email already in use",
                "This email address is already registered to another account."
            ), "text/html");
        }

        try
        {
            var confirmed = await _users.ConfirmEmailChangeAsync(
                userId,
                PasswordResetToken.Hash(token),
                nowUtc);

            if (!confirmed)
            {
                return Content(BuildResultHtml(
                    false,
                    "Link invalid or expired",
                    invalidMessage
                ), "text/html");
            }
        }
        catch (MongoWriteException ex)
            when (ex.WriteError?.Category == ServerErrorCategory.DuplicateKey)
        {
            return Content(BuildResultHtml(
                false,
                "Email already in use",
                "This email address is already registered to another account."
            ), "text/html");
        }

        return Content(BuildResultHtml(
            true,
            "Email Changed Successfully!",
            "Your WardrobeIQ email address has been updated successfully. Please sign in again."
        ), "text/html");
    }

    // ---------- Change password ----------

    [Authorize]
    [HttpPut("change-password")]
    public async Task<IActionResult> ChangePassword(
    ChangePasswordRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.NewPassword) ||
            request.NewPassword.Length < 6)
        {
            return BadRequest(new
            {
                message = "New password must be at least 6 characters."
            });
        }

        var user = await _users.GetByIdAsync(CurrentUserId);

        if (user == null)
            return NotFound();

        if (!BCrypt.Net.BCrypt.Verify(
            request.CurrentPassword,
            user.PasswordHash))
        {
            return BadRequest(new
            {
                message = "Current password is incorrect."
            });
        }

        var newHash = BCrypt.Net.BCrypt.HashPassword(
            request.NewPassword);

        var updatedUser = await _users.UpdatePasswordHashAsync(
            CurrentUserId,
            newHash);

        if (updatedUser == null)
            return NotFound();

        var newToken = _jwt.GenerateToken(updatedUser);

        return Ok(new AuthResponse(
            newToken,
            updatedUser.Id,
            updatedUser.Name,
            updatedUser.Email));
    }
}
