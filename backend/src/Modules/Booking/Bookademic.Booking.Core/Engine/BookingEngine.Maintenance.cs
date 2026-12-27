using Bookademic.Booking.Contracts;
using Bookademic.Booking.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace Bookademic.Booking.Core.Engine;

internal sealed partial class BookingEngine
{
    // ---- US-16 (#20) – Melih ---------------------------------------------------------------------
    // FR-M3-11: when a device goes into maintenance, M3 calls this inside its IUnitOfWork. Every reservation goes
    // through TransitionAsync, so the FR-M2-08 check, the status_changes row, the xmin concurrency check and the
    // ReservationStatusChanged event (delivered after commit, ADR-0003) are the same as for a single cancellation.

    /// <summary>
    /// Cancels the PENDING and APPROVED reservations of <paramref name="resourceId"/> that start after now and returns
    /// how many were cancelled. A reservation that has already started (startsAt ≤ now) is kept, the same rule as
    /// US-09 (CANCELLATION_WINDOW_PASSED). CHECKED_IN reservations are never cancelled (FR-M2-08 does not allow it).
    /// </summary>
    public async Task<int> CancelUpcomingAsync(Guid resourceId, Guid changedBy, Cause cause, string? reason,
        CancellationToken ct = default)
    {
        var normalizedReason = ReservationRules.NormalizeReason(reason);   // > 500 characters → 400
        var now = clock.GetUtcNow();

        // Only the active rows of one resource, so the list is short; the start time is compared in memory.
        var candidates = await db.Reservations
            .Where(r => r.ResourceId == resourceId
                        && (r.Status == ReservationStatus.PENDING || r.Status == ReservationStatus.APPROVED))
            .ToListAsync(ct);

        var upcoming = candidates
            .Where(r => r.StartsAt > now)
            .OrderBy(r => r.StartsAt)
            .Select(r => r.Id)
            .ToList();

        foreach (var reservationId in upcoming)
            await TransitionAsync(reservationId, ReservationStatus.CANCELLED, changedBy, cause, normalizedReason, ct);

        return upcoming.Count;
    }
}
