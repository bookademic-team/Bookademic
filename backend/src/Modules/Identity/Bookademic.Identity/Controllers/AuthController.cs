using Bookademic.Identity.Contracts;
using Bookademic.Identity.Services;
using Bookademic.SharedKernel;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Bookademic.Identity.Controllers;

/// <summary>
/// OpenAPI tag M1. POST /auth/register – US-01 Mehmet ([AllowAnonymous]); POST /auth/login – US-02 Mehmet ([AllowAnonymous]).
/// Pattern: thin controller → Service (rules + LINQ) → DbContext. See backend/README.md "Writing a story".
/// Every action needs a token unless it has [AllowAnonymous] (fallback policy, ADR-0002).
/// </summary>
[ApiController]
[Route(ApiRoutes.Prefix + "/auth")]
public class AuthController(RegistrationService registration, LoginService login) : ControllerBase
{
    /// <summary>US-01: 201 + User; 400 EMAIL_DOMAIN_NOT_ALLOWED / VALIDATION_ERROR; 409 EMAIL_ALREADY_REGISTERED.</summary>
    [HttpPost("register")]
    [AllowAnonymous]
    public async Task<ActionResult<UserDto>> Register(RegisterRequest request, CancellationToken ct)
    {
        var user = await registration.RegisterAsync(request, ct);
        return Created($"/{ApiRoutes.Prefix}/users/{user.Id}", user);
    }

    /// <summary>US-02: 200 + TokenResponse; 400 VALIDATION_ERROR; 401 UNAUTHORIZED (same body for unknown e-mail and wrong password).</summary>
    [HttpPost("login")]
    [AllowAnonymous]
    public async Task<ActionResult<TokenResponse>> Login(LoginRequest request, CancellationToken ct) =>
        Ok(await login.LoginAsync(request, ct));
}
