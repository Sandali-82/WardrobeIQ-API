namespace WardrobeApi.Models;

public sealed class PublicApiSettings
{
    public const string SectionName = "PublicApi";

    public string BaseUrl { get; set; } = string.Empty;
}

