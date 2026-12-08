using Bookademic.Booking.Contracts;
using Bookademic.Booking.Core.Persistence;
using Bookademic.SharedKernel.Events;
using Microsoft.EntityFrameworkCore;
using NpgsqlTypes;

namespace Bookademic.Booking.Core.Engine;

/// <summary>
/// M2 implementation of IBookingEngine. Split into partial files by owner to avoid merge conflicts:
///   BookingEngine.cs        – Mürsel: create (US-06), approve/reject (US-08), complete, read methods
///   BookingEngine.Cancel.cs – Sıla:   cancel (US-09)
/// </summary>
#pragma warning disable CS9113 // policies, events and clock are used by CreateAsync (US-06) and the transitions.
internal sealed partial class BookingEngine(
    BookingDbContext db,
    IEnumerable<IEligibilityPolicy> policies,
    IEventPublisher events,
    TimeProvider clock) : IBookingEngine
#pragma warning restore CS9113
{

    // ---- US-06 (#10) – Mürsel ------------------------------------------------------------------
    public Task<ReservationSnapshot> CreateAsync(CreateReservation command, CancellationToken ct = default) =>
        throw new NotImplementedException("US-06 (#10) – Mürsel");

    // ---- US-08 (#12) – Mürsel ------------------------------------------------------------------
    public Task<ReservationSnapshot> ApproveAsync(Guid reservationId, Guid changedBy, CancellationToken ct = default) =>
        throw new NotImplementedException("US-08 (#12) – Mürsel");

    public Task<ReservationSnapshot> RejectAsync(Guid reservationId, Guid changedBy, string reason, CancellationToken ct = default) =>
        throw new NotImplementedException("US-08 (#12) – Mürsel");

    // ---- used by US-14 (#18) and the ADR-0003 completion job – Mürsel --------------------------
    public Task<ReservationSnapshot> CompleteAsync(Guid reservationId, Guid changedBy, Cause cause, string? reason, CancellationToken ct = default) =>
        throw new NotImplementedException("CompleteAsync – Mürsel (needed by US-14)");

    // ---- read methods (skeleton, so M3/M4 can build on them from day one) -----------------------
    public async Task<ReservationSnapshot?> GetAsync(Guid reservationId, CancellationToken ct = default)
    {
        var reservation = await db.Reservations.AsNoTracking().FirstOrDefaultAsync(r => r.Id == reservationId, ct);
        return reservation?.ToSnapshot();
    }

    public Task<bool> HasActiveReservationAsync(Guid resourceId, CancellationToken ct = default) =>
        db.Reservations.AnyAsync(r => r.ResourceId == resourceId && (r.Status == ReservationStatus.PENDING || r.Status == ReservationStatus.APPROVED || r.Status == ReservationStatus.CHECKED_IN), ct);

    public Task<int> CountApprovedAsync(Guid ownerId, IReadOnlyCollection<Guid> resourceIds, CancellationToken ct = default) =>
        db.Reservations.CountAsync(r => r.OwnerId == ownerId
                                        && r.Status == ReservationStatus.APPROVED
                                        && resourceIds.Contains(r.ResourceId), ct);

    public async Task<IReadOnlySet<Guid>> FindBusyResourcesAsync(IReadOnlyCollection<Guid> resourceIds,
        DateTimeOffset from, DateTimeOffset to, CancellationToken ct = default)
    {
        var range = new NpgsqlRange<DateTime>(from.UtcDateTime, true, to.UtcDateTime, false);
        var busy = await db.Reservations
            .Where(r => resourceIds.Contains(r.ResourceId) && (r.Status == ReservationStatus.PENDING || r.Status == ReservationStatus.APPROVED || r.Status == ReservationStatus.CHECKED_IN) && r.Period.Overlaps(range))
            .Select(r => r.ResourceId)
            .Distinct()
            .ToListAsync(ct);
        return busy.ToHashSet();
    }
}
