using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;
using Microsoft.AspNetCore.RateLimiting;
using WardrobeApi.DTOs;
using WardrobeApi.Repositories;
using WardrobeApi.Services;

namespace WardrobeApi.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class ProfileController : ControllerBase
{
    private readonly IUserRepository _users;
    private readonly IGeminiService _gemini;
    private readonly ILogger<ProfileController> _logger;

    public ProfileController(IUserRepository users, IGeminiService gemini, ILogger<ProfileController> logger)
    {
        _users = users;
        _gemini = gemini;
        _logger = logger;
    }

    private string CurrentUserId =>
        User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub")!;

    // ---------- Face shape ----------

    [HttpPost("face-shape")]
    public async Task<ActionResult<FaceShapeResponse>> CalculateFaceShape(FaceShapeRequest request)
    {
        if (request.ForeheadWidth <= 0 || request.CheekboneWidth <= 0 ||
            request.JawlineWidth <= 0 || request.FaceLength <= 0)
        {
            return BadRequest(new { message = "All measurements must be greater than zero." });
        }

        var (shape, explanation) = FaceShapeCalculator.Classify(
            request.ForeheadWidth, request.CheekboneWidth, request.JawlineWidth, request.FaceLength);

        await _users.UpdateFaceShapeAsync(CurrentUserId, shape);

        return Ok(new FaceShapeResponse(shape, explanation));
    }

    [HttpGet("face-shape")]
    public async Task<ActionResult<object>> GetFaceShape()
    {
        var user = await _users.GetByIdAsync(CurrentUserId);
        if (user?.FaceShape == null)
            return NotFound(new { message = "No face shape calculated yet." });

        return Ok(new { faceShape = user.FaceShape });
    }

    // ---------- Body shape ----------

    [HttpPost("body-shape")]
    public async Task<ActionResult<BodyShapeResponse>> CalculateBodyShape(BodyShapeRequest request)
    {
        if (request.ShoulderWidth <= 0 || request.BustWidth <= 0 ||
            request.WaistWidth <= 0 || request.HipWidth <= 0)
        {
            return BadRequest(new { message = "All measurements must be greater than zero." });
        }

        var (shape, explanation) = BodyShapeCalculator.Classify(
            request.ShoulderWidth, request.BustWidth, request.WaistWidth, request.HipWidth);

        await _users.UpdateBodyShapeAsync(CurrentUserId, shape);

        return Ok(new BodyShapeResponse(shape, explanation));
    }

    [HttpGet("body-shape")]
    public async Task<ActionResult<object>> GetBodyShape()
    {
        var user = await _users.GetByIdAsync(CurrentUserId);
        if (user?.BodyShape == null)
            return NotFound(new { message = "No body shape calculated yet." });

        return Ok(new { bodyShape = user.BodyShape });
    }

    // ---------- Skin undertone (photo-based, via Gemini vision) ----------
    [EnableRateLimiting("GeminiAI")]
    [HttpPost("undertone")]
    public async Task<ActionResult<UndertoneResponse>> AnalyzeUndertone(UndertoneRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.ImageBase64))
            return BadRequest(new { message = "An image is required." });

        try
        {
            var (undertone, explanation) = await _gemini.AnalyzeSkinUndertoneAsync(
                request.ImageBase64, request.MimeType);

            await _users.UpdateSkinUndertoneAsync(CurrentUserId, undertone);

            return Ok(new UndertoneResponse(undertone, explanation));
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogError(
                "Skin undertone analysis failed. Exception type: {ExceptionType}",
                ex.GetType().Name);

            return StatusCode(502, new
            {
                message = "Couldn't analyze the photo right now."
            });
        }
    }

    [HttpGet("undertone")]
    public async Task<ActionResult<object>> GetUndertone()
    {
        var user = await _users.GetByIdAsync(CurrentUserId);
        if (user?.SkinUndertone == null)
            return NotFound(new { message = "No skin undertone analyzed yet." });

        return Ok(new { skinUndertone = user.SkinUndertone });
    }

    // ---------- Styling guide (combines all three, occasion-independent) ----------
    [EnableRateLimiting("GeminiAI")]
    [HttpGet("styling-guide")]
    public async Task<ActionResult<StylingGuideResponse>> GetStylingGuide()
    {
        var user = await _users.GetByIdAsync(CurrentUserId);

        if (user?.FaceShape == null && user?.BodyShape == null && user?.SkinUndertone == null)
        {
            return BadRequest(new
            {
                message = "Calculate your face shape, body shape, or skin undertone first to get a styling guide."
            });
        }

        try
        {
            var guide = await _gemini.GetStylingGuideAsync(user.FaceShape, user.BodyShape, user.SkinUndertone);
            return Ok(new StylingGuideResponse(
                guide.Necklines, guide.Hairstyles, guide.Sleeves, guide.Silhouettes, guide.Colors, guide.Avoid));
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogError(
                "Styling guide generation failed. Exception type: {ExceptionType}",
                ex.GetType().Name);

            return StatusCode(502, new
            {
                message = "Couldn't build a styling guide right now."
            });
        }
    }
}