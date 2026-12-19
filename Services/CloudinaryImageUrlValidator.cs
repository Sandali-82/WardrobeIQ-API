using Microsoft.Extensions.Options;
using WardrobeApi.Models;

namespace WardrobeApi.Services;

public class CloudinaryImageUrlValidator
{
    private static readonly HashSet<string> AllowedExtensions =
        new(StringComparer.OrdinalIgnoreCase)
        {
            "jpg",
            "jpeg",
            "png",
            "webp"
        };

    private readonly string _cloudName;

    public CloudinaryImageUrlValidator(
        IOptions<CloudinarySettings> options)
    {
        _cloudName = options.Value.CloudName;

        if (string.IsNullOrWhiteSpace(_cloudName))
        {
            throw new InvalidOperationException(
                "Cloudinary cloud name is missing.");
        }
    }

    public bool IsValidForUser(string? imageUrl, string userId)
    {
        if (string.IsNullOrWhiteSpace(imageUrl) ||
            string.IsNullOrWhiteSpace(userId))
        {
            return false;
        }

        if (!Uri.TryCreate(imageUrl, UriKind.Absolute, out var uri))
            return false;

        // Only allow the exact Cloudinary HTTPS delivery host.
        if (uri.Scheme != Uri.UriSchemeHttps ||
            !string.Equals(
                uri.Host,
                "res.cloudinary.com",
                StringComparison.OrdinalIgnoreCase) ||
            !uri.IsDefaultPort)
        {
            return false;
        }

        // Reject credentials, query strings and fragments.
        if (!string.IsNullOrEmpty(uri.UserInfo) ||
            !string.IsNullOrEmpty(uri.Query) ||
            !string.IsNullOrEmpty(uri.Fragment))
        {
            return false;
        }

        var path = uri.AbsolutePath;

        if (string.IsNullOrEmpty(path) ||
            !path.StartsWith("/", StringComparison.Ordinal) ||
            path.EndsWith("/", StringComparison.Ordinal))
        {
            return false;
        }

        var segments = path[1..].Split('/');

        // Reject empty or unexpected path segments.
        if (segments.Any(string.IsNullOrEmpty))
            return false;

        // Expected:
        // cloudName/image/upload/[optional version]/wardrobe/userId/guid.ext

        if (segments.Length < 6)
            return false;

        if (!string.Equals(
                segments[0],
                _cloudName,
                StringComparison.Ordinal))
        {
            return false;
        }

        if (segments[1] != "image" ||
            segments[2] != "upload")
        {
            return false;
        }

        var index = 3;

        // Cloudinary may include a version segment such as v1234567890.
        if (IsVersionSegment(segments[index]))
        {
            index++;
        }

        // Exactly three remaining segments:
        // wardrobe / userId / guid.ext
        if (segments.Length != index + 3)
            return false;

        if (segments[index] != "wardrobe")
            return false;

        if (!string.Equals(
                segments[index + 1],
                userId,
                StringComparison.Ordinal))
        {
            return false;
        }

        var filename = segments[index + 2];

        var extensionSeparator = filename.LastIndexOf('.');

        if (extensionSeparator <= 0 ||
            extensionSeparator == filename.Length - 1)
        {
            return false;
        }

        var guidPart = filename[..extensionSeparator];
        var extension = filename[(extensionSeparator + 1)..];

        if (!Guid.TryParseExact(guidPart, "N", out _))
            return false;

        if (!AllowedExtensions.Contains(extension))
            return false;

        return true;
    }

    private static bool IsVersionSegment(string segment)
    {
        return segment.Length > 1 &&
               segment[0] == 'v' &&
               segment[1..].All(char.IsAsciiDigit);
    }
}
