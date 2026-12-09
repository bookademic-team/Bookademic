using Bookademic.Booking.Contracts;

namespace Bookademic.Booking.Core.Engine;

internal sealed partial class BookingEngine
{
    // ---- US-09 (#13) – Sıla ----------------------------------------------------------------------
    // Rules: only before the start (409 CANCELLATION_WINDOW_PASSED), only PENDING/APPROVED,
    // write a status_changes row, publish ReservationStatusChanged (Cause from the caller).
    // The ownership check (403 for another user's booking) is done in the endpoint, not here,
    // because M4 (US-20) cancels other people's appointments with Cause.DAY_CANCELLED.
    public Task<ReservationSnapshot> CancelAsync(Guid reservationId, Guid changedBy, Cause cause, string? reason, CancellationToken ct = default) =>
        throw new NotImplementedException("US-09 (#13) – Sıla");
}
