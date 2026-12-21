using Bookademic.Booking.Core.Services;
using Bookademic.SharedKernel;
using Bookademic.SharedKernel.Security;
using Microsoft.AspNetCore.Mvc;

namespace Bookademic.Booking.Core.Controllers;

/// <summary>OpenAPI tag M2. GET /me/calendar – US-10 (#14) Emir.</summary>
[ApiController]
[Route(ApiRoutes.Prefix + "/me/calendar")]
public sealed class CalendarController(CalendarService calendar) : ControllerBase
{
    /// <summary>
    /// getMyCalendar (FR-M2-11) – every signed-in user sees only their own bookings in [from, to), ordered by start.
    /// 400 VALIDATION_ERROR (from or to missing), 400 INVALID_INTERVAL (to ≤ from), 401.
    /// </summary>
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<CalendarEntryDto>>> Get([FromQuery] CalendarRange range, CancellationToken ct) =>
        Ok(await calendar.GetAsync(User.GetUserId(), range.From!.Value, range.To!.Value, ct));
}
