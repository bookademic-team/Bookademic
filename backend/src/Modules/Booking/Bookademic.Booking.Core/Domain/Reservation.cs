using Bookademic.Booking.Contracts;
using NpgsqlTypes;

namespace Bookademic.Booking.Core.Domain;

/// <summary>
/// booking.reservations: one row for every lab reservation AND every appointment (database.md §2.2).
/// Period is a half-open [start, end) tstzrange in UTC; the EXCLUDE constraint works on it.
/// State transitions are added in US-06 / US-08 / US-09 (state table: docs/architecture/uml.md).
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
