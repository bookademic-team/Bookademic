using Bookademic.Identity.Services;
using Bookademic.SharedKernel;
using Bookademic.SharedKernel.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Bookademic.Identity.Controllers;

/// <summary>OpenAPI tag M1. GET /reports/usage – US-05 (#9) Sıla.</summary>
[ApiController]
[Route(ApiRoutes.Prefix + "/reports")]
public sealed class ReportsController(UsageReportService reports) : ControllerBase
{
    /// <summary>
    /// getUsageReport (FR-M1-09, UC-7): usage per lab resource and per office-hour schedule in [from, to] (Istanbul days).
    /// 400 VALIDATION_ERROR (from or to missing, or from after to), 401, 403 (not SECRETARY or ADMIN).
    /// </summary>
    [HttpGet("usage")]
    [Authorize(Policy = Policies.SecretaryOrAdmin)]
    public async Task<ActionResult<UsageReportDto>> Usage([FromQuery] UsageReportRange range, CancellationToken ct) =>
        Ok(await reports.GetAsync(range.From!.Value, range.To!.Value, ct));
}
