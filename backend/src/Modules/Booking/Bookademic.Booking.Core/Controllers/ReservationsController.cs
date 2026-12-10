using Bookademic.Booking.Contracts;
using Bookademic.Booking.Core.Services;
using Bookademic.SharedKernel;
using Bookademic.SharedKernel.Errors;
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
    /// </summary>
    [HttpPost]
    [Authorize(Roles = Roles.Student)]
    public async Task<ActionResult<ReservationDto>> Create(NewReservation request, CancellationToken ct)
    {
        var created = await engine.CreateAsync(new CreateReservation(
            ReservationKind.LAB,
            request.ResourceId!.Value,
            User.GetUserId(),
            request.StartsAt!.Value,
            request.EndsAt!.Value,
            request.Purpose,
            ReservationStatus.PENDING), ct);

        return Created($"/{ApiRoutes.Prefix}/reservations/{created.Id}", ReservationDto.From(created));
    }

    /// <summary>
    /// getReservation (US-06) – the owner, a research assistant or an admin; anyone else gets 403.
    /// 404 NOT_FOUND for an unknown id.
    /// </summary>
    [HttpGet("{reservationId:guid}")]
    public async Task<ActionResult<ReservationDto>> GetById(Guid reservationId, CancellationToken ct)
    {
        var reservation = await engine.GetAsync(reservationId, ct)
                          ?? throw DomainException.NotFound("Reservation not found.");

        var isLabManager = User.IsInRole(Roles.ResearchAssistant) || User.IsInRole(Roles.Admin);
        if (reservation.OwnerId != User.GetUserId() && !isLabManager)
            throw DomainException.Forbidden("You can only see your own reservations.");

        return ReservationDto.From(reservation);
    }
}
