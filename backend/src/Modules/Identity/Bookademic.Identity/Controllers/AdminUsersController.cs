using Bookademic.Identity.Contracts;
using Bookademic.Identity.Services;
using Bookademic.SharedKernel;
using Bookademic.SharedKernel.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Bookademic.Identity.Controllers;

/// <summary>
/// OpenAPI tag M1. GET /admin/users, PUT /admin/users/{userId}/role – US-03 (#7) Mehmet.
/// ADMIN only: any other role → 403 FORBIDDEN, no token → 401 (ADR-0002).
/// </summary>
[ApiController]
[Route(ApiRoutes.Prefix + "/admin/users")]
[Authorize(Roles = Roles.Admin)]
public sealed class AdminUsersController(RoleAssignmentService roles) : ControllerBase
{
    /// <summary>listUsers: accounts for the role screen (SCR-09), optional search by name or e-mail.</summary>
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<UserDto>>> List([FromQuery] string? search, CancellationToken ct) =>
        Ok(await roles.ListAsync(search, ct));

    /// <summary>assignUserRole (FR-M1-05, FR-M1-06): 200 User, 400, 401, 403, 404.</summary>
    [HttpPut("{userId:guid}/role")]
    public async Task<ActionResult<UserDto>> AssignRole(Guid userId, RoleUpdate request, CancellationToken ct) =>
        Ok(await roles.AssignAsync(User.GetUserId(), userId, request, ct));
}
