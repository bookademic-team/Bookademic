using Bookademic.Booking.Contracts;
using Bookademic.Lab.Services;
using Bookademic.SharedKernel;
using Bookademic.SharedKernel.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Bookademic.Lab.Controllers;

/// <summary>
/// US-15 (#19) Mirac: device handover, OpenAPI tag M3 under /reservations. RESEARCH_ASSISTANT only, else 403 FORBIDDEN.
/// 404 NOT_FOUND for an unknown reservation, 409 INVALID_STATE_TRANSITION when its status does not allow the action.
/// ReservationSnapshot has the fields of the OpenAPI <c>Reservation</c>.
/// </summary>
[ApiController]
[Route(ApiRoutes.Prefix + "/reservations/{reservationId:guid}")]
[Authorize(Roles = Roles.ResearchAssistant)]
public sealed class HandoverController(HandoverService handover) : ControllerBase
{
    /// <summary>issueHandoverCode – 201 with the code. It is shown only here.</summary>
    [HttpPost("handover-code")]
    public async Task<ActionResult<HandoverCodeDto>> IssueCode(Guid reservationId, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await handover.IssueCodeAsync(reservationId, ct));

    /// <summary>checkInReservation – 200 CHECKED_IN, 400 INVALID_HANDOVER_CODE / VALIDATION_ERROR.</summary>
    [HttpPost("check-in")]
    public async Task<ActionResult<ReservationSnapshot>> CheckIn(Guid reservationId, CheckInRequest request, CancellationToken ct) =>
        await handover.CheckInAsync(reservationId, request.Code!, User.GetUserId(), ct);

    /// <summary>returnReservation – 200 COMPLETED.</summary>
    [HttpPost("return")]
    public async Task<ActionResult<ReservationSnapshot>> Return(Guid reservationId, CancellationToken ct) =>
        await handover.ReturnAsync(reservationId, User.GetUserId(), ct);
}
