using Bookademic.Booking.Contracts;
using Bookademic.Booking.Core.Services;
using Bookademic.SharedKernel;
using Bookademic.SharedKernel.Errors;
using Bookademic.SharedKernel.Persistence;
using Bookademic.SharedKernel.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Bookademic.Booking.Core.Controllers;

/// <summary>
/// OpenAPI tag M2. POST, GET /reservations, GET /{id}, POST /{id}/approve, /{id}/reject, GET /{id}/history – US-06/US-08 Mürsel;
/// POST /{id}/cancel – US-09 Sıla (owner only, else 403).
/// Pattern: thin controller → Service (rules + LINQ) → DbContext. Here the "service" is IBookingEngine,
/// because every reservation goes through it (ADR-0001 rule 1). See backend/README.md "Writing a story".
/// Every action needs a token unless it has [AllowAnonymous] (fallback policy, ADR-0002).
/// </summary>
[ApiController]
[Route(ApiRoutes.Prefix + "/reservations")]
public partial class ReservationsController(IBookingEngine engine) : ControllerBase  // partial: Sıla writes in ReservationsController.Cancel.cs
{
    /// <summary>
    /// createReservation (US-06) – a student requests a lab device or room; it starts as PENDING and waits for US-08.
    /// 201, 400 VALIDATION_ERROR / INVALID_INTERVAL, 401, 403 FORBIDDEN / LAB_APPROVAL_REQUIRED / TRAINING_REQUIRED,
    /// 404 NOT_FOUND, 409 RESOURCE_IN_MAINTENANCE / SLOT_UNAVAILABLE.
    /// One transaction for the check and the insert: the lock of M3 against a parallel maintenance (US-16) lasts until commit.
    /// </summary>
    [HttpPost]
    [Authorize(Roles = Roles.Student)]
    public async Task<ActionResult<ReservationDto>> Create(NewReservation request,
        [FromServices] IUnitOfWork unitOfWork, CancellationToken ct)
    {
        var command = new CreateReservation(
            ReservationKind.LAB,
            request.ResourceId!.Value,
            User.GetUserId(),
            request.StartsAt!.Value,
            request.EndsAt!.Value,
            request.Purpose,
            ReservationStatus.PENDING);
        var created = await unitOfWork.ExecuteAsync(token => engine.CreateAsync(command, token), ct);

        return Created($"/{ApiRoutes.Prefix}/reservations/{created.Id}", ReservationDto.From(created));
    }

    /// <summary>
    /// listReservations (US-08, US-09) – students see their own; RESEARCH_ASSISTANT/ADMIN all LAB reservations.
    /// Approval queue: <c>?kind=LAB&amp;status=PENDING</c>. 400 for an unknown enum value or to ≤ from.
    /// </summary>
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ReservationDto>>> List([FromQuery] ReservationFilter filter,
        [FromServices] ReservationQueryService queries, CancellationToken ct) =>
        Ok(await queries.ListAsync(User.GetUserId(), IsLabManager, filter, ct));

    /// <summary>
    /// getReservation (US-06) – the owner, a research assistant or an admin; anyone else gets 403.
    /// 404 NOT_FOUND for an unknown id.
    /// </summary>
    [HttpGet("{reservationId:guid}")]
    public async Task<ActionResult<ReservationDto>> GetById(Guid reservationId, CancellationToken ct) =>
        ReservationDto.From(await GetVisibleAsync(reservationId, ct));

    /// <summary>approveReservation (US-08) – PENDING → APPROVED. 403 for other roles, 404, 409 INVALID_STATE_TRANSITION.</summary>
    [HttpPost("{reservationId:guid}/approve")]
    [Authorize(Policy = Policies.LabManagers)]
    public async Task<ActionResult<ReservationDto>> Approve(Guid reservationId, CancellationToken ct) =>
        ReservationDto.From(await engine.ApproveAsync(reservationId, User.GetUserId(), ct));

    /// <summary>rejectReservation (US-08) – PENDING → REJECTED with a reason of 5–500 characters (else 400 VALIDATION_ERROR).</summary>
    [HttpPost("{reservationId:guid}/reject")]
    [Authorize(Policy = Policies.LabManagers)]
    public async Task<ActionResult<ReservationDto>> Reject(Guid reservationId, ReasonRequest request, CancellationToken ct) =>
        ReservationDto.From(await engine.RejectAsync(reservationId, User.GetUserId(), request.Reason!, ct));

    /// <summary>getReservationHistory (US-08) – same visibility as getReservation; oldest first.</summary>
    [HttpGet("{reservationId:guid}/history")]
    public async Task<ActionResult<IReadOnlyList<StatusChangeDto>>> History(Guid reservationId,
        [FromServices] ReservationQueryService queries, CancellationToken ct)
    {
        await GetVisibleAsync(reservationId, ct);
        return Ok(await queries.HistoryAsync(reservationId, ct));
    }

    private bool IsLabManager => User.IsInRole(Roles.ResearchAssistant) || User.IsInRole(Roles.Admin);

    /// <summary>404 if it does not exist, 403 if the caller is neither the owner nor a lab manager.</summary>
    private async Task<ReservationSnapshot> GetVisibleAsync(Guid reservationId, CancellationToken ct)
    {
        var reservation = await engine.GetAsync(reservationId, ct)
                          ?? throw DomainException.NotFound("Reservation not found.");

        if (reservation.OwnerId != User.GetUserId() && !IsLabManager)
            throw DomainException.Forbidden("You can only see your own reservations.");

        return reservation;
    }
}
