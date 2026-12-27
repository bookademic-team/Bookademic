using Bookademic.Booking.Contracts;
using Bookademic.SharedKernel.Errors;
using NpgsqlTypes;

namespace Bookademic.Booking.Core.Domain;

/// <summary>
/// booking.reservations: one row for every lab reservation AND every appointment (database.md §2.2).
/// Period is a half-open [start, end) tstzrange in UTC; the EXCLUDE constraint works on it.
/// The allowed status changes are in <see cref="MoveTo"/> (state table: docs/architecture/uml.md, FR-M2-08).
/// </summary>
public sealed class Reservation
{
    private Reservation() { } // EF Core

    public Reservation(Guid id, ReservationKind kind, Guid resourceId, Guid ownerId,
        DateTimeOffset startsAt, DateTimeOffset endsAt, string? purpose, ReservationStatus status)
    {
        Id = id;
        Kind = kind;
        ResourceId = resourceId;
        OwnerId = ownerId;
        Period = new NpgsqlRange<DateTime>(startsAt.UtcDateTime, true, endsAt.UtcDateTime, false);
        Purpose = purpose;
        Status = status;
    }

    public Guid Id { get; private set; }
    public ReservationKind Kind { get; private set; }
    public Guid ResourceId { get; private set; }
    public Guid OwnerId { get; private set; }
    public NpgsqlRange<DateTime> Period { get; private set; }
    public string? Purpose { get; private set; }
    public ReservationStatus Status { get; private set; }
    public DateTime CreatedAt { get; private set; }

    public DateTimeOffset StartsAt => new(DateTime.SpecifyKind(Period.LowerBound, DateTimeKind.Utc));
    public DateTimeOffset EndsAt => new(DateTime.SpecifyKind(Period.UpperBound, DateTimeKind.Utc));

    /// <summary>
    /// FR-M2-08: the only status changes the system allows. Anything else → 409 INVALID_STATE_TRANSITION.
    /// Used by approve/reject (US-08), cancel (US-09), complete (US-14, ADR-0003), check-in (US-15) and no-show (ADR-0008).
    /// </summary>
    private static readonly Dictionary<ReservationStatus, ReservationStatus[]> AllowedTransitions = new()
    {
        [ReservationStatus.PENDING] = [ReservationStatus.APPROVED, ReservationStatus.REJECTED, ReservationStatus.CANCELLED],
        [ReservationStatus.APPROVED] = [ReservationStatus.CHECKED_IN, ReservationStatus.CANCELLED, ReservationStatus.COMPLETED,
            ReservationStatus.NO_SHOW],
        [ReservationStatus.CHECKED_IN] = [ReservationStatus.COMPLETED],
        // REJECTED, CANCELLED, COMPLETED and NO_SHOW are final.
    };

    public static bool CanMove(ReservationStatus from, ReservationStatus to) =>
        AllowedTransitions.TryGetValue(from, out var targets) && targets.Contains(to);

    /// <summary>
    /// Changes the status and returns the history row for it (FR-M2-09). The caller adds the row and saves both
    /// in one SaveChanges, so the change and its history are always written together.
    /// </summary>
    public StatusChange MoveTo(ReservationStatus to, Guid changedBy, string? reason)
    {
        if (!CanMove(Status, to))
            throw DomainException.Conflict(ErrorCodes.InvalidStateTransition,
                $"A {Status} reservation cannot become {to}.");

        var change = new StatusChange(Id, Status, to, changedBy, reason);
        Status = to;
        return change;
    }

    public ReservationSnapshot ToSnapshot() =>
        new(Id, Kind, ResourceId, OwnerId, StartsAt, EndsAt, Purpose, Status,
            new DateTimeOffset(DateTime.SpecifyKind(CreatedAt, DateTimeKind.Utc)));
}

/// <summary>booking.status_changes: append-only history, one row per transition including creation.</summary>
public sealed class StatusChange
{
    private StatusChange() { } // EF Core

    public StatusChange(Guid reservationId, ReservationStatus? fromStatus, ReservationStatus toStatus,
        Guid changedBy, string? reason)
    {
        ReservationId = reservationId;
        FromStatus = fromStatus;
        ToStatus = toStatus;
        ChangedBy = changedBy;
        Reason = reason;
    }

    public long Id { get; private set; }
    public Guid ReservationId { get; private set; }
    public ReservationStatus? FromStatus { get; private set; }
    public ReservationStatus ToStatus { get; private set; }
    public Guid ChangedBy { get; private set; }
    public DateTime ChangedAt { get; private set; }
    public string? Reason { get; private set; }
}
