namespace WardrobeApi.Models;

public sealed class EmailSettings
{
    public const string SectionName = "EmailSettings";

    public string SenderName { get; set; } = string.Empty;
    public string SenderEmail { get; set; } = string.Empty;
    public string BrevoApiKey { get; set; } = string.Empty;
}
