using Bookademic.Lab.Services;
using Bookademic.SharedKernel;
using Bookademic.SharedKernel.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Bookademic.Lab.Controllers;

/// <summary>
/// OpenAPI tag M3. GET, POST /lab-approvals – US-13 Melih (INSTRUCTOR; uses IAppointmentLookup).
/// Pattern: thin controller → Service (rules + LINQ) → DbContext. See backend/README.md "Writing a story".
/// Every action needs a token unless it has [AllowAnonymous] (fallback policy, ADR-0002).
/// </summary>
[ApiController]
[Route(ApiRoutes.Prefix + "/lab-approvals")]
public class LabApprovalsController(LabApprovalService approvals) : ControllerBase
{
    /// <summary>
    /// grantLabApproval – 201, 400 VALIDATION_ERROR (missing field, expiresOn in the past), 401,
    /// 403 FORBIDDEN (not INSTRUCTOR, not an own OFFICE_HOUR appointment, or not APPROVED/COMPLETED), 404 NOT_FOUND.
    /// </summary>
    [HttpPost]
    [Authorize(Roles = Roles.Instructor)]
    public async Task<ActionResult<LabApprovalDto>> Grant(NewLabApproval request, CancellationToken ct)
    {
        var granted = await approvals.GrantAsync(request, User.GetUserId(), ct);
        return StatusCode(201, granted);
    }

    /// <summary>
    /// listLabApprovals – lab panel for RESEARCH_ASSISTANT and ADMIN; an instructor sees the approvals they granted,
    /// a student their own. SECRETARY gets 403. activeOnly defaults to true.
    /// </summary>
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<LabApprovalDto>>> List(
        [FromQuery] Guid? studentId, [FromQuery] string? deviceCategory, [FromQuery] bool activeOnly = true,
        CancellationToken ct = default) =>
        Ok(await approvals.ListAsync(User.GetUserId(), User.GetRole(), studentId, deviceCategory, activeOnly, ct));
}
