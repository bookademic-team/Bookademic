using Bookademic.Booking.Contracts;
using Bookademic.Booking.Core.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Bookademic.Booking.Core.Services;

/// <summary>US-05 (#9) Sıla: IReservationStatistics for the usage report of M1 (read-only).</summary>
public sealed class ReservationStatistics(BookingDbContext db) : IReservationStatistics
{
    public async Task<IReadOnlyList<ReservationSnapshot>> ListStartingInAsync(ReservationKind kind, DateTimeOffset from,
        DateTimeOffset to, CancellationToken ct = default)
    {
        // StartsAt is not a column: the time is the tstzrange "period" (UTC DateTime bounds), as in CalendarService.
        var fromUtc = from.UtcDateTime;
        var toUtc = to.UtcDateTime;
        var rows = await db.Reservations.AsNoTracking()
            .Where(r => r.Kind == kind && r.Period.LowerBound >= fromUtc && r.Period.LowerBound < toUtc)
            .ToListAsync(ct);
        return rows.Select(r => r.ToSnapshot()).ToList();
    }
}
