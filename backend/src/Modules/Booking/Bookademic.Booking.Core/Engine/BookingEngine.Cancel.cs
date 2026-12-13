using Bookademic.Booking.Contracts;
using Bookademic.Booking.Core.Domain;
using Bookademic.SharedKernel.Errors;
using Microsoft.EntityFrameworkCore;

namespace Bookademic.Booking.Core.Engine;

internal sealed partial class BookingEngine
{
    // ---- US-09 (#13) – Sıla ----------------------------------------------------------------------
    // Order (docs/architecture/sequence/US-09.md): 404 → 409 CANCELLATION_WINDOW_PASSED (started) →
    // 409 INVALID_STATE_TRANSITION (not PENDING/APPROVED, FR-M2-08) → UPDATE + status_changes row in one
    // SaveChanges → ReservationStatusChanged after commit (ADR-0003).
    // The ownership check (403 for another user's booking) is done in the endpoint, not here,
    // because M4 (US-20) cancels other people's appointments with Cause.DAY_CANCELLED.

    /// <summary>
    /// Cancels a PENDING or APPROVED reservation or appointment before it starts. The row leaves the partial
    /// EXCLUDE constraint (active statuses only), so the interval or slot is free again at once.
    /// </summary>
    public async Task<ReservationSnapshot> CancelAsync(Guid reservationId, Guid changedBy, Cause cause, string? reason,
        CancellationToken ct = default)
    {
        var normalizedReason = ReservationRules.NormalizeReason(reason);   // > 500 characters → 400

        var reservation = await db.Reservations.FirstOrDefaultAsync(r => r.Id == reservationId, ct)
                          ?? throw DomainException.NotFound("Reservation not found.");

        EnsureNotStarted(reservation.StartsAt, clock.GetUtcNow());

        // Same path as approve/reject: FR-M2-08 check (409), history row, optimistic concurrency on xmin, event.
        return await TransitionAsync(reservationId, ReservationStatus.CANCELLED, changedBy, cause, normalizedReason, ct);
    }

    /// <summary>
    /// US-09: a booking can be cancelled only before its start time. At or after startsAt → 409 CANCELLATION_WINDOW_PASSED.
    /// Both values are instants (UTC), so the time zone does not change the result.
    /// </summary>
    internal static void EnsureNotStarted(DateTimeOffset startsAt, DateTimeOffset now)
    {
        if (now >= startsAt)
            throw DomainException.Conflict(ErrorCodes.CancellationWindowPassed,
                "This booking has already started and can no longer be cancelled.");
    }
}
