using Bookademic.Identity.Contracts;
using Bookademic.Identity.Services;
using Bookademic.SharedKernel;
using Bookademic.SharedKernel.Security;
using Microsoft.AspNetCore.Mvc;

namespace Bookademic.Identity.Controllers;

/// <summary>
/// OpenAPI tag M1. GET /users/me – US-02 Mehmet.
/// Pattern: thin controller → Service (rules + LINQ) → DbContext. See backend/README.md "Writing a story".
/// Every action needs a token unless it has [AllowAnonymous] (fallback policy, ADR-0002).
/// </summary>
[ApiController]
[Route(ApiRoutes.Prefix + "/users")]
public class UsersController(LoginService users) : ControllerBase
{
    /// <summary>US-02: the caller's User with role (the Web App routes by it); 401 without a valid token.</summary>
    [HttpGet("me")]
    public async Task<ActionResult<UserDto>> Me(CancellationToken ct) =>
        Ok(await users.GetCurrentAsync(User.GetUserId(), ct));
}
