using Bookademic.Booking.Contracts;
using Bookademic.SharedKernel.Errors;
using Microsoft.EntityFrameworkCore;

namespace Bookademic.Booking.Core.Engine;

internal sealed partial class BookingEngine
{
    // ---- US-08 (#12) – Mürsel: requests nobody answered before their start time ------------------------
    // Not part of IBookingEngine: only M2's own PendingExpiryJob calls it.

    internal const string ExpiredReason = "Expired: not approved before the start time";

    /// <summary>
    /// Every PENDING reservation whose start time has passed → CANCELLED with Cause.EXPIRED, one transition each
    /// (history row, xmin check, event). changedBy is the owner, because status_changes.changed_by must be a real user.
    /// A request that someone approves or rejects at the same moment is skipped (the other change wins).
    /// Returns how many were closed.
    /// </summary>
    internal async Task<int> ExpireStartedRequestsAsync(CancellationToken ct = default)
    {
        var now = clock.GetUtcNow().UtcDateTime;

        var started = await db.Reservations.AsNoTracking()
            .Where(r => r.Status == ReservationStatus.PENDING && r.Period.LowerBound <= now)
            .Select(r => new { r.Id, r.OwnerId })
            .ToListAsync(ct);

        var closed = 0;
        foreach (var request in started)
        {
            try
            {
                await TransitionAsync(request.Id, ReservationStatus.CANCELLED, request.OwnerId, Cause.EXPIRED,
                    ExpiredReason, ct);
                closed++;
            }
            catch (DomainException ex) when (ex.Status == 409)
            {
                // Approved, rejected or cancelled by someone else since the query: nothing to do.
            }
        }
        return closed;
    }
}
