using Bookademic.Booking.Contracts;
using Bookademic.OfficeHours.Services;
using Bookademic.SharedKernel;
using Bookademic.SharedKernel.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Bookademic.OfficeHours.Controllers;

/// <summary>
/// OpenAPI tag M4. POST /appointments, GET /appointments/my – US-18 Emir (STUDENT; IUnitOfWork + IBookingEngine);
/// GET /appointments/incoming – US-19 Emir.
/// Pattern: thin controller → Service (rules + LINQ) → DbContext. See backend/README.md "Writing a story".
/// Every action needs a token unless it has [AllowAnonymous] (fallback policy, ADR-0002).
/// </summary>
[ApiController]
[Route(ApiRoutes.Prefix + "/appointments")]
public class AppointmentsController(AppointmentService service) : ControllerBase
{
    /// <summary>US-18: book a free slot with a topic. 201 APPROVED; 400 VALIDATION_ERROR / INVALID_INTERVAL;
    /// 403; 404; 409 SLOT_UNAVAILABLE / DAILY_APPOINTMENT_LIMIT.</summary>
    [HttpPost]
    [Authorize(Roles = Roles.Student)]
    public async Task<ActionResult<AppointmentDto>> Book(NewAppointment request, CancellationToken ct)
    {
        var created = await service.BookAsync(User.GetUserId(), request, ct);
        return Created($"/{ApiRoutes.Prefix}/appointments/{created.Id}", created);
    }

    /// <summary>US-18: the caller's own appointments, ordered by start time. 400 INVALID_INTERVAL, 403.</summary>
    [HttpGet("my")]
    [Authorize(Roles = Roles.Student)]
    public async Task<ActionResult<IReadOnlyList<AppointmentDto>>> My(
        [FromQuery] DateTimeOffset? from, [FromQuery] DateTimeOffset? to, [FromQuery] ReservationStatus? status,
        CancellationToken ct) =>
        Ok(await service.ListMineAsync(User.GetUserId(), from, to, status, ct));
}
