using System.ComponentModel.DataAnnotations;

namespace WardrobeApi.DTOs;

public record ResendEmailConfirmationRequest(
    [param: Required, EmailAddress] string Email
);
