using Bookademic.Lab.Services;
using Bookademic.SharedKernel.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Bookademic.Lab.Controllers;

// Owner: Melih. US-16 (#20): POST and DELETE /resources/{resourceId}/maintenance (FR-M3-11).
// Same controller as ResourcesController.cs, in its own file like ResourcesController.Search.cs.
public partial class ResourcesController
{
    /// <summary>
    /// startMaintenance – RESEARCH_ASSISTANT or ADMIN. 200 MaintenanceResult (resource + number of cancelled reservations),
    /// 400 VALIDATION_ERROR (reason not 5–500 characters), 401, 403 FORBIDDEN, 404 NOT_FOUND, 409 RESOURCE_IN_MAINTENANCE.
    /// The service comes as an action parameter (backend/README.md: the other file owns the constructor).
    /// </summary>
    [HttpPost("{resourceId:guid}/maintenance")]
    [Authorize(Policy = Policies.LabManagers)]
    public async Task<ActionResult<MaintenanceResult>> StartMaintenance(Guid resourceId, MaintenanceRequest request,
        [FromServices] MaintenanceService maintenance, CancellationToken ct) =>
        await maintenance.StartAsync(resourceId, request, User.GetUserId(), ct);

    /// <summary>endMaintenance – RESEARCH_ASSISTANT or ADMIN. 200 Resource (AVAILABLE), 401, 403 FORBIDDEN, 404 NOT_FOUND.</summary>
    [HttpDelete("{resourceId:guid}/maintenance")]
    [Authorize(Policy = Policies.LabManagers)]
    public async Task<ActionResult<ResourceDto>> EndMaintenance(Guid resourceId,
        [FromServices] MaintenanceService maintenance, CancellationToken ct) =>
        await maintenance.EndAsync(resourceId, ct);
}
