using Bookademic.Booking.Contracts;
using Bookademic.SharedKernel.Errors;
using Microsoft.EntityFrameworkCore;

namespace Bookademic.Booking.Core.Engine;

internal sealed partial class BookingEngine
{
    // ---- US-15 (#19) – Mirac ---------------------------------------------------------------------
    // M3 owns the handover code and calls this in the same transaction in which the code becomes used.

    /// <summary>APPROVED → CHECKED_IN, only for lab reservations: an appointment is never handed over.</summary>
    public async Task<ReservationSnapshot> CheckInAsync(Guid reservationId, Guid changedBy, CancellationToken ct = default)
    {
        var reservation = await db.Reservations.AsNoTracking().FirstOrDefaultAsync(r => r.Id == reservationId, ct)
                          ?? throw DomainException.NotFound("Reservation not found.");

        if (reservation.Kind != ReservationKind.LAB)
            throw DomainException.Conflict(ErrorCodes.InvalidStateTransition, "Only lab reservations can be checked in.");

        return await TransitionAsync(reservationId, ReservationStatus.CHECKED_IN, changedBy, Cause.USER, reason: null, ct);
    }
}
