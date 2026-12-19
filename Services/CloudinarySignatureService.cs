using System.Globalization;
using CloudinaryDotNet;
using Microsoft.Extensions.Options;
using WardrobeApi.DTOs;
using WardrobeApi.Models;

namespace WardrobeApi.Services;

public class CloudinarySignatureService : ICloudinarySignatureService
{
    private const string AllowedFormats = "jpg,jpeg,png,webp";

    private readonly CloudinarySettings _settings;

    public CloudinarySignatureService(IOptions<CloudinarySettings> options)
    {
        _settings = options.Value;

        if (string.IsNullOrWhiteSpace(_settings.CloudName) ||
            string.IsNullOrWhiteSpace(_settings.ApiKey) ||
            string.IsNullOrWhiteSpace(_settings.ApiSecret))
        {
            throw new InvalidOperationException(
                "Cloudinary configuration is missing.");
        }
    }

    public CloudinaryUploadSignatureResponse CreateUploadSignature(
        string userId)
    {
        if (string.IsNullOrWhiteSpace(userId))
            throw new ArgumentException(
                "User ID is required.", nameof(userId));

        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

        var publicId = $"wardrobe/{userId}/{Guid.NewGuid():N}";
        var assetFolder = $"wardrobe/{userId}";

        // Keep every signed value in its exact upload-request string form.
        var parameters = new SortedDictionary<string, object>
        {
            ["allowed_formats"] = AllowedFormats,
            ["asset_folder"] = assetFolder,
            ["overwrite"] = "false",
            ["public_id"] = publicId,
            ["timestamp"] = timestamp.ToString(
                CultureInfo.InvariantCulture)
        };

        var account = new Account(
            _settings.CloudName,
            _settings.ApiKey,
            _settings.ApiSecret);

        var cloudinary = new Cloudinary(account);

        var signature = cloudinary.Api.SignParameters(parameters);

        var uploadUrl =
            $"https://api.cloudinary.com/v1_1/{_settings.CloudName}/image/upload";

        return new CloudinaryUploadSignatureResponse(
            CloudName: _settings.CloudName,
            ApiKey: _settings.ApiKey,
            UploadUrl: uploadUrl,
            Timestamp: timestamp,
            Signature: signature,
            PublicId: publicId,
            AssetFolder: assetFolder,
            AllowedFormats: AllowedFormats,
            Overwrite: false
        );
    }
}
