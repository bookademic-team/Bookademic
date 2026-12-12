using System.ComponentModel.DataAnnotations;
using Bookademic.Booking.Contracts;
using Bookademic.Booking.Core.Services;
using Bookademic.SharedKernel.Errors;
using Bookademic.SharedKernel.Security;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace Bookademic.Booking.Core.Controllers;

// Owner: Sıla. US-09 (#13): POST /reservations/{id}/cancel
// Same controller as ReservationsController.cs, split into its own file so two people never edit the same file.
public partial class ReservationsController
{
    /// <summary>
    /// cancelReservation (US-09, FR-M2-10) – the owner cancels a lab reservation or an appointment before it starts.
    /// 200 CANCELLED, 401, 403 FORBIDDEN (another user's booking), 404 NOT_FOUND,
    /// 409 CANCELLATION_WINDOW_PASSED (already started) / INVALID_STATE_TRANSITION (not PENDING or APPROVED).
    /// The engine comes as an action parameter (backend/README.md: the other file owns the constructor).
    /// The body is optional: no body, <c>{}</c> or <c>{ "reason": "…" }</c> (OpenAPI OptionalReasonRequest).
    /// </summary>
    [HttpPost("{reservationId:guid}/cancel")]
    public async Task<ActionResult<ReservationDto>> Cancel(Guid reservationId,
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] OptionalReasonRequest? request,
        [FromServices] IBookingEngine bookings, CancellationToken ct)
    {
        var callerId = User.GetUserId();

        var reservation = await bookings.GetAsync(reservationId, ct)
                          ?? throw DomainException.NotFound("Reservation not found.");

        // FR-M2-10: only the owner. Staff use their own flows (reject US-08, day cancellation US-20).
        if (reservation.OwnerId != callerId)
            throw DomainException.Forbidden("You can only cancel your own bookings.");

        var cancelled = await bookings.CancelAsync(reservationId, callerId, Cause.USER, request?.Reason, ct);
        return ReservationDto.From(cancelled);
    }
}

/// <summary>
/// Optional body of POST /reservations/{id}/cancel (OpenAPI <c>OptionalReasonRequest</c>) – US-09 (#13), Sıla.
/// The reason is stored in booking.status_changes and shown to the host of a cancelled appointment (US-04).
/// Longer than 500 characters → 400 VALIDATION_ERROR before the engine runs.
/// </summary>
public sealed class OptionalReasonRequest
{
    [StringLength(500)]
    public string? Reason { get; init; }
}
