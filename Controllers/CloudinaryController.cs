using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Mvc;
using WardrobeApi.DTOs;
using WardrobeApi.Services;

namespace WardrobeApi.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class CloudinaryController : ControllerBase
{
    private readonly ICloudinarySignatureService _signatureService;

    public CloudinaryController(
        ICloudinarySignatureService signatureService)
    {
        _signatureService = signatureService;
    }

    [HttpPost("upload-signature")]
    [EnableRateLimiting("CloudinaryUploadSignature")]
    public ActionResult<CloudinaryUploadSignatureResponse> CreateUploadSignature()
    {
        var userId =
            User.FindFirstValue(ClaimTypes.NameIdentifier) ??
            User.FindFirstValue("sub");

        if (string.IsNullOrWhiteSpace(userId))
            return Unauthorized();

        var result = _signatureService.CreateUploadSignature(userId);

        return Ok(result);
    }
}
