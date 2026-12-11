using Bookademic.OfficeHours.Services;
using Bookademic.SharedKernel.Security;
using Microsoft.AspNetCore.Mvc;

namespace Bookademic.OfficeHours.Controllers;

// Owner: Mirac. US-20 (#24): POST /office-hours/{id}/cancellations
// Same controller as OfficeHoursController.cs, split into its own file so two people never edit the same file.
public partial class OfficeHoursController
{
    /// <summary>US-20: cancel one day of a schedule. SECRETARY, ADMIN or the host (checked in the service, the host
    /// is an INSTRUCTOR or RESEARCH_ASSISTANT, so no role policy here). 200 DayCancellationResult;
    /// 400 VALIDATION_ERROR (reason not 5–500 characters, date missing or before today); 401; 403; 404.</summary>
    [HttpPost("{scheduleId:guid}/cancellations")]
    public async Task<ActionResult<DayCancellationResult>> CancelDay(
        Guid scheduleId, DayCancellationRequest request, [FromServices] DayCancellationService cancellations,
        CancellationToken ct) =>
        Ok(await cancellations.CancelDayAsync(scheduleId, User.GetUserId(), User.GetRole(), request, ct));
}
