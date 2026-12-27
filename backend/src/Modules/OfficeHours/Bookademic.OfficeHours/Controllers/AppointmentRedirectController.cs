using Bookademic.OfficeHours.Services;
using Bookademic.SharedKernel;
using Bookademic.SharedKernel.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Bookademic.OfficeHours.Controllers;

/// <summary>
/// OpenAPI tag M4. POST /appointments/{appointmentId}/redirect – US-21 (#25) Emir.
/// A separate controller on the same route prefix as AppointmentsController, so US-21 and US-22 do not edit the same file.
/// </summary>
[ApiController]
[Route(ApiRoutes.Prefix + "/appointments")]
public sealed class AppointmentRedirectController(RedirectService redirects) : ControllerBase
{
    /// <summary>
    /// redirectAppointment (FR-M4-08) – 201 with the new appointment; the old one is CANCELLED and the student is notified.
    /// 400 VALIDATION_ERROR (targetSlotId missing, note over 500, target not a support slot), 401,
    /// 403 (not an INSTRUCTOR, or not an appointment of the caller's own office hours), 404,
    /// 409 NO_AVAILABLE_SLOT / CANCELLATION_WINDOW_PASSED / INVALID_STATE_TRANSITION / DAILY_APPOINTMENT_LIMIT.
    /// </summary>
    [HttpPost("{appointmentId:guid}/redirect")]
    [Authorize(Roles = Roles.Instructor)]
    public async Task<ActionResult<AppointmentDto>> Redirect(Guid appointmentId, RedirectRequest request, CancellationToken ct)
    {
        var created = await redirects.RedirectAsync(User.GetUserId(), appointmentId, request, ct);
        return Created($"/{ApiRoutes.Prefix}/appointments/{created.Id}", created);
    }
}
