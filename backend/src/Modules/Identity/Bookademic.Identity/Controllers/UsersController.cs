using Bookademic.SharedKernel;
using Microsoft.AspNetCore.Mvc;

namespace Bookademic.Identity.Controllers;

/// <summary>
/// OpenAPI tag M1. GET /users/me – US-02 Mehmet.
/// Pattern: thin controller → Service (rules + LINQ) → DbContext. See backend/README.md "Writing a story".
/// Every action needs a token unless it has [AllowAnonymous] (fallback policy, ADR-0002).
/// </summary>
[ApiController]
[Route(ApiRoutes.Prefix + "/users")]
public class UsersController : ControllerBase
{
}
