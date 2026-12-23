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
    /// 403; 404; 409 SLOT_UNAVAILABLE / DAILY_APPOINTMENT_LIMIT.
    /// US-22 (Mürsel): relatedReservationId makes it a help appointment; 403 unless it is the caller's own APPROVED or
    /// CHECKED_IN lab reservation, 400 if the slot is not a support hour.</summary>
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

    /// <summary>US-19: appointments on the caller's own hours for one date (Europe/Istanbul), ordered by start time;
    /// cancelled ones are included and flagged by status. 400 VALIDATION_ERROR (date missing or not yyyy-MM-dd), 403.</summary>
    [HttpGet("incoming")]
    [Authorize(Policy = Policies.StaffOnly)]
    public async Task<ActionResult<IReadOnlyList<AppointmentDto>>> Incoming([FromQuery] DateOnly? date, CancellationToken ct) =>
        Ok(await service.ListIncomingAsync(User.GetUserId(), date, ct));
}
