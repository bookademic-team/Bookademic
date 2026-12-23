using Bookademic.Booking.Contracts;
using Bookademic.Booking.Core.Persistence;
using Bookademic.SharedKernel.Errors;
using Microsoft.EntityFrameworkCore;

namespace Bookademic.Booking.Core.Services;

/// <summary>
/// US-15 (#19), ADR-0008 §3: finds the APPROVED lab reservations that ended more than 15 minutes ago without a check-in
/// and closes them as NO_SHOW through IBookingEngine. Called by NoShowJob.
/// </summary>
internal sealed class NoShowService(BookingDbContext db, IBookingEngine engine, TimeProvider clock)
{
    internal static readonly TimeSpan Grace = TimeSpan.FromMinutes(15);

    /// <summary>
    /// Returns how many reservations were closed. changedBy is the research assistant who approved the request (from the
    /// history), so it is always a real user. A reservation that changes at the same moment is skipped.
    /// </summary>
    public async Task<int> CloseMissedAsync(CancellationToken ct = default)
    {
        var endedBefore = (clock.GetUtcNow() - Grace).UtcDateTime;

        var missed = await db.Reservations.AsNoTracking()
            .Where(r => r.Kind == ReservationKind.LAB && r.Status == ReservationStatus.APPROVED
                        && r.Period.UpperBound < endedBefore)
            .Select(r => new
            {
                r.Id,
                ApprovedBy = db.StatusChanges
                    .Where(s => s.ReservationId == r.Id && s.ToStatus == ReservationStatus.APPROVED)
                    .OrderByDescending(s => s.Id)
                    .Select(s => (Guid?)s.ChangedBy)
                    .FirstOrDefault(),
                r.OwnerId
            })
            .ToListAsync(ct);

        var closed = 0;
        foreach (var reservation in missed)
        {
            try
            {
                await engine.MarkNoShowAsync(reservation.Id, reservation.ApprovedBy ?? reservation.OwnerId, reason: null, ct);
                closed++;
            }
            catch (DomainException e) when (e.Code == ErrorCodes.InvalidStateTransition)
            {
                // Checked in or closed by someone else since the query: the other change wins.
            }
        }
        return closed;
    }
}
