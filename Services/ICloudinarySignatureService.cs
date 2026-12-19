using WardrobeApi.DTOs;

namespace WardrobeApi.Services;

public interface ICloudinarySignatureService
{
    CloudinaryUploadSignatureResponse CreateUploadSignature(string userId);
}
