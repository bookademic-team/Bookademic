using System.ComponentModel.DataAnnotations;
using Bookademic.Identity.Domain;

namespace Bookademic.Identity.Contracts;

/// <summary>OpenAPI <c>RegisterRequest</c> (v0.2.3). Invalid fields → 400 VALIDATION_ERROR via [ApiController].</summary>
public sealed record RegisterRequest(
    [Required, EmailAddress, StringLength(254)] string Email,
    [Required, StringLength(128, MinimumLength = 8)] string Password,
    [Required, StringLength(100, MinimumLength = 2)] string FullName);

/// <summary>OpenAPI <c>LoginRequest</c>.</summary>
public sealed record LoginRequest(
    [Required, EmailAddress] string Email,
    [Required] string Password);

/// <summary>OpenAPI <c>User</c>. Never contains the password hash.</summary>
public sealed record UserDto(Guid Id, string Email, string FullName, string Role)
{
    public static UserDto From(User user) => new(user.Id, user.Email, user.FullName, user.Role);
}

/// <summary>OpenAPI <c>TokenResponse</c>.</summary>
public sealed record TokenResponse(string AccessToken, string TokenType, int ExpiresIn, UserDto User);
