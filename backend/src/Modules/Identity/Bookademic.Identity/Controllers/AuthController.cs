using Bookademic.SharedKernel;
using Microsoft.AspNetCore.Mvc;

namespace Bookademic.Identity.Controllers;

/// <summary>
/// OpenAPI tag M1. POST /auth/register – US-01 Mehmet ([AllowAnonymous]); POST /auth/login – US-02 Mehmet ([AllowAnonymous]).
/// Pattern: thin controller → Service (rules + LINQ) → DbContext. See backend/README.md "Writing a story".
/// Every action needs a token unless it has [AllowAnonymous] (fallback policy, ADR-0002).
/// </summary>
[ApiController]
[Route(ApiRoutes.Prefix + "/auth")]
public class AuthController : ControllerBase
{
}
