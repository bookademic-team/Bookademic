using Bookademic.SharedKernel;
using Microsoft.AspNetCore.Mvc;

namespace Bookademic.Lab.Controllers;

/// <summary>
/// OpenAPI tag M3. GET, POST /lab-approvals – US-13 Melih (INSTRUCTOR; uses IAppointmentLookup).
/// Pattern: thin controller → Service (rules + LINQ) → DbContext. See backend/README.md "Writing a story".
/// Every action needs a token unless it has [AllowAnonymous] (fallback policy, ADR-0002).
/// </summary>
[ApiController]
[Route(ApiRoutes.Prefix + "/lab-approvals")]
public class LabApprovalsController : ControllerBase
{
}
