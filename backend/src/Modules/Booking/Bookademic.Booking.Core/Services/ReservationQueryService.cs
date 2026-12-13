using Bookademic.Booking.Contracts;
using Bookademic.Booking.Core.Persistence;
using Bookademic.SharedKernel.Errors;
using Microsoft.EntityFrameworkCore;

namespace Bookademic.Booking.Core.Services;

/// <summary>
/// US-08 (#12): read-only queries of the reservations screen and the approval queue (SCR-08).
/// Status changes are not here; they always go through IBookingEngine.
/// </summary>
public sealed class ReservationQueryService(BookingDbContext db)
{
    /// <summary>
    /// listReservations: students (and every role except lab managers) see only their own reservations;
    /// RESEARCH_ASSISTANT and ADMIN see all LAB reservations plus their own. Ordered by start time.
    /// <c>from</c>/<c>to</c> keep the reservations that overlap [from, to).
    /// </summary>
    public async Task<IReadOnlyList<ReservationDto>> ListAsync(Guid callerId, bool isLabManager, ReservationFilter filter, CancellationToken ct)
    {
        // ASP.NET binds any number to an enum (?status=7), so undefined values are rejected here.
        if (filter.Kind is { } k && !Enum.IsDefined(k))
            throw DomainException.BadRequest(ErrorCodes.ValidationError, $"Unknown kind '{(int)k}'.");
        if (filter.Status is { } st && !Enum.IsDefined(st))
            throw DomainException.BadRequest(ErrorCodes.ValidationError, $"Unknown status '{(int)st}'.");
        if (filter.From is { } f && filter.To is { } t && t <= f)
            throw DomainException.BadRequest(ErrorCodes.InvalidInterval, "to must be later than from.");

        var query = db.Reservations.AsNoTracking()
            .Where(r => r.OwnerId == callerId || (isLabManager && r.Kind == ReservationKind.LAB));

        if (filter.Kind is { } kind) query = query.Where(r => r.Kind == kind);
        if (filter.Status is { } status) query = query.Where(r => r.Status == status);
        if (filter.From is { } from)
        {
            var fromUtc = from.UtcDateTime;
            query = query.Where(r => r.Period.UpperBound > fromUtc);
        }
        if (filter.To is { } to)
        {
            var toUtc = to.UtcDateTime;
            query = query.Where(r => r.Period.LowerBound < toUtc);
        }

        var rows = await query.OrderBy(r => r.Period.LowerBound).ThenBy(r => r.Id).ToListAsync(ct);
        return rows.Select(r => ReservationDto.From(r.ToSnapshot())).ToList();
    }

    /// <summary>getReservationHistory: oldest first (FR-M2-09). The caller checks who may see the reservation.</summary>
    public async Task<IReadOnlyList<StatusChangeDto>> HistoryAsync(Guid reservationId, CancellationToken ct)
    {
        var rows = await db.StatusChanges.AsNoTracking()
            .Where(s => s.ReservationId == reservationId)
            .OrderBy(s => s.ChangedAt).ThenBy(s => s.Id)
            .ToListAsync(ct);
        return rows.Select(StatusChangeDto.Of).ToList();
    }
}
