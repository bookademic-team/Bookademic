using Bookademic.Booking.Contracts;
using Bookademic.Booking.Core.Domain;
using Bookademic.Booking.Core.Persistence;
using Bookademic.SharedKernel.Errors;
using Bookademic.SharedKernel.Events;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace Bookademic.Booking.Core.Engine;

/// <summary>
/// M2 implementation of IBookingEngine. Split into partial files by owner to avoid merge conflicts:
///   BookingEngine.cs        – Mürsel: create (US-06), approve/reject (US-08), complete, read methods
///   BookingEngine.Cancel.cs – Sıla:   cancel (US-09)
///   BookingEngine.Maintenance.cs – Melih: cancel the upcoming reservations of a resource (US-16)
///   BookingEngine.CheckIn.cs – Mirac: hand a device over (US-15)
/// </summary>
internal sealed partial class BookingEngine(
    BookingDbContext db,
    IEnumerable<IEligibilityPolicy> policies,
    IEventPublisher events,
    TimeProvider clock) : IBookingEngine
{

    // ---- US-06 (#10) – Mürsel ------------------------------------------------------------------
    // Order (docs/architecture/sequence/US-06.md): interval (400) → eligibility policies of the kind
    // (404 / 409 maintenance / 403) → overlap (409) → insert reservation + first history row.
    public async Task<ReservationSnapshot> CreateAsync(CreateReservation command, CancellationToken ct = default)
    {
        ReservationRules.EnsureValidInterval(command.StartsAt, command.EndsAt, clock.GetUtcNow());

        foreach (var policy in policies.Where(p => p.Kind == command.Kind))
        {
            var result = await policy.CheckAsync(command, ct);
            if (!result.Allowed)
                throw new DomainException(result.Status, result.ErrorCode ?? ErrorCodes.Forbidden, result.Detail);
        }

        var reservation = new Reservation(Guid.NewGuid(), command.Kind, command.ResourceId, command.OwnerId,
            command.StartsAt, command.EndsAt, ReservationRules.NormalizePurpose(command.Purpose), command.InitialStatus);

        // First check: a clear 409 in the normal case, without relying on the database error.
        if (await OverlapsActiveAsync(reservation.ResourceId, reservation.Period, ct))
            throw SlotUnavailable();

        var history = new StatusChange(reservation.Id, fromStatus: null, reservation.Status, command.OwnerId, reason: null);
        db.Reservations.Add(reservation);
        db.StatusChanges.Add(history);
        try
        {
            // One SaveChanges = one transaction for both rows (or the caller's IUnitOfWork transaction).
            await db.SaveChangesAsync(ct);
        }
        catch (Exception e) when (IsTakenByParallelRequest(e))
        {
            // Second check: a parallel request took the interval between our SELECT and INSERT.
            // The EXCLUDE constraint rejected this insert (23P01), or PostgreSQL ended a deadlock of parallel
            // overlapping inserts with it (40P01); nothing was written.
            db.Entry(history).State = EntityState.Detached;
            db.Entry(reservation).State = EntityState.Detached;
            throw SlotUnavailable();
        }

        // Inside an IUnitOfWork this is delivered after commit (ADR-0003). Creation sends no notification.
        await events.PublishAsync(new ReservationStatusChanged(reservation.Id, reservation.Kind, reservation.ResourceId,
            reservation.OwnerId, From: null, To: reservation.Status, ChangedBy: command.OwnerId, Cause.USER, Reason: null,
            OccurredAt: clock.GetUtcNow()), ct);

        return reservation.ToSnapshot();
    }

    private Task<bool> OverlapsActiveAsync(Guid resourceId, NpgsqlRange<DateTime> period, CancellationToken ct) =>
        db.Reservations.AnyAsync(r => r.ResourceId == resourceId
                                      && (r.Status == ReservationStatus.PENDING || r.Status == ReservationStatus.APPROVED || r.Status == ReservationStatus.CHECKED_IN)
                                      && r.Period.Overlaps(period), ct);

    /// <summary>
    /// Parallel overlapping inserts wait for each other in the EXCLUDE constraint. Usually the later one gets 23P01; if
    /// they wait in a circle, PostgreSQL cancels one of them with 40P01 and another one goes on. For the client both mean
    /// that the time was just taken. EF wraps 40P01 in one more exception, because it counts as a transient error.
    /// </summary>
    private static bool IsTakenByParallelRequest(Exception exception)
    {
        for (var e = exception; e is not null; e = e.InnerException)
        {
            if (e is PostgresException postgres)
                return postgres.SqlState is PostgresErrorCodes.ExclusionViolation or PostgresErrorCodes.DeadlockDetected;
        }

        return false;
    }

    private static DomainException SlotUnavailable() =>
        DomainException.Conflict(ErrorCodes.SlotUnavailable, "The resource is already booked for this time.");

    // ---- US-08 (#12) – Mürsel ------------------------------------------------------------------
    public async Task<ReservationSnapshot> ApproveAsync(Guid reservationId, Guid changedBy, CancellationToken ct = default)
    {
        var reservation = await db.Reservations.AsNoTracking().FirstOrDefaultAsync(r => r.Id == reservationId, ct)
                          ?? throw DomainException.NotFound("Reservation not found.");

        // A request whose time has already started cannot be approved any more: the student may not come, and the
        // PendingExpiryJob closes it as CANCELLED (Cause.EXPIRED). Other statuses get the normal FR-M2-08 message below.
        if (reservation.Status == ReservationStatus.PENDING && clock.GetUtcNow() >= reservation.StartsAt)
            throw DomainException.Conflict(ErrorCodes.InvalidStateTransition,
                "The requested time has already started, so this request can no longer be approved.");

        return await TransitionAsync(reservationId, ReservationStatus.APPROVED, changedBy, Cause.USER, reason: null, ct);
    }

    public Task<ReservationSnapshot> RejectAsync(Guid reservationId, Guid changedBy, string reason, CancellationToken ct = default) =>
        TransitionAsync(reservationId, ReservationStatus.REJECTED, changedBy, Cause.USER, ReservationRules.RequireReason(reason), ct);

    // ---- used by US-14 (#18) and the ADR-0003 completion job – Mürsel --------------------------
    public Task<ReservationSnapshot> CompleteAsync(Guid reservationId, Guid changedBy, Cause cause, string? reason, CancellationToken ct = default) =>
        TransitionAsync(reservationId, ReservationStatus.COMPLETED, changedBy, cause, ReservationRules.NormalizeReason(reason), ct);

    /// <summary>
    /// The one place that changes a status (approve, reject, complete; Sıla can use it for cancel too):
    /// 404 if missing → 409 INVALID_STATE_TRANSITION if FR-M2-08 does not allow it → reservation UPDATE and
    /// status_changes INSERT in one SaveChanges (FR-M2-09) → ReservationStatusChanged after commit (ADR-0003).
    /// </summary>
    private async Task<ReservationSnapshot> TransitionAsync(Guid reservationId, ReservationStatus to, Guid changedBy,
        Cause cause, string? reason, CancellationToken ct)
    {
        var reservation = await db.Reservations.FirstOrDefaultAsync(r => r.Id == reservationId, ct)
                          ?? throw DomainException.NotFound("Reservation not found.");

        var from = reservation.Status;
        var change = reservation.MoveTo(to, changedBy, reason);   // throws 409 if not allowed
        db.StatusChanges.Add(change);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Someone else changed this reservation after we read it (e.g. two research assistants clicked at once).
            // Nothing of ours was written; the other change wins.
            db.Entry(change).State = EntityState.Detached;
            db.Entry(reservation).State = EntityState.Detached;
            throw DomainException.Conflict(ErrorCodes.InvalidStateTransition,
                "The reservation was changed by someone else. Reload it and try again.");
        }

        await events.PublishAsync(new ReservationStatusChanged(reservation.Id, reservation.Kind, reservation.ResourceId,
            reservation.OwnerId, from, to, changedBy, cause, reason, clock.GetUtcNow()), ct);

        return reservation.ToSnapshot();
    }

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
