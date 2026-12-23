using Bookademic.Booking.Contracts;
using Bookademic.Booking.Core.Domain;
using Bookademic.SharedKernel.Errors;
using Microsoft.EntityFrameworkCore;

namespace Bookademic.Booking.Core.Engine;

internal sealed partial class BookingEngine
{
    // ---- ADR-0008 – Mürsel (partial file next to BookingEngine.cs / .Cancel.cs) -----------------------------------------------------------------------
    // Order: 404 → 409 not a lab reservation → 409 not started yet → 409 INVALID_STATE_TRANSITION
    // (not APPROVED, FR-M2-08) → UPDATE + status_changes row in one SaveChanges → event after commit.

    internal const string DefaultNoShowReason = "No-show: not checked in";

    /// <summary>
    /// Closes an APPROVED lab reservation whose device was never picked up. NO_SHOW is not an active status,
    /// so the row leaves the partial EXCLUDE constraint like CANCELLED does. The US-15 job calls this after
    /// endsAt + 15 minutes with changedBy = the research assistant who approved the request.
    /// </summary>
    public async Task<ReservationSnapshot> MarkNoShowAsync(Guid reservationId, Guid changedBy, string? reason,
        CancellationToken ct = default)
    {
        var normalizedReason = ReservationRules.NormalizeReason(reason) ?? DefaultNoShowReason;   // > 500 → 400

        var reservation = await db.Reservations.AsNoTracking().FirstOrDefaultAsync(r => r.Id == reservationId, ct)
                          ?? throw DomainException.NotFound("Reservation not found.");

        EnsureCanBeNoShow(reservation.Kind, reservation.StartsAt, clock.GetUtcNow());

        // Same path as every other change: FR-M2-08 check (only APPROVED → NO_SHOW), history row, xmin, event.
        return await TransitionAsync(reservationId, ReservationStatus.NO_SHOW, changedBy, Cause.AUTO_COMPLETED,
            normalizedReason, ct);
    }

    /// <summary>
    /// ADR-0008: only lab reservations can be a no-show (an appointment is completed by ADR-0003), and only once
    /// they have started. Both are 409 INVALID_STATE_TRANSITION, because the status change is not allowed yet / here.
    /// </summary>
    internal static void EnsureCanBeNoShow(ReservationKind kind, DateTimeOffset startsAt, DateTimeOffset now)
    {
        if (kind != ReservationKind.LAB)
            throw DomainException.Conflict(ErrorCodes.InvalidStateTransition,
                "Only lab reservations can be marked as no-show.");
        if (now < startsAt)
            throw DomainException.Conflict(ErrorCodes.InvalidStateTransition,
                "A reservation that has not started yet cannot be marked as no-show.");
    }
}
