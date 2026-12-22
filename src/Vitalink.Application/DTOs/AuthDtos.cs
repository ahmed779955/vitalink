using System.ComponentModel.DataAnnotations;

namespace Vitalink.Application.DTOs;

public record LoginRequest(
    [property: Required, EmailAddress] string Email,
    [property: Required] string Password);

public record AuthUserDto(int Id, string FullName, string Email, string Role, int? PatientId);

public record LoginResponse(string AccessToken, DateTime ExpiresAtUtc, AuthUserDto User);

public record ChangePasswordRequest(
    [property: Required] string CurrentPassword,
    [property: Required, MinLength(8)] string NewPassword);
