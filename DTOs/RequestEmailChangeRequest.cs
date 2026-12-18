
using System.ComponentModel.DataAnnotations;

namespace WardrobeApi.DTOs;

public class RequestEmailChangeRequest
{
    [Required]
    [EmailAddress]
    public string NewEmail { get; set; } = string.Empty;

    [Required]
    public string CurrentPassword { get; set; } = string.Empty;
}
