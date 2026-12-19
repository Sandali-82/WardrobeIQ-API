namespace WardrobeApi.DTOs;

public record CloudinaryUploadSignatureResponse(
    string CloudName,
    string ApiKey,
    string UploadUrl,
    long Timestamp,
    string Signature,
    string PublicId,
    string AssetFolder,
    string AllowedFormats,
    bool Overwrite
);
