namespace Bookademic.Booking.Contracts;

/// <summary>
/// The ONLY way to create a reservation or change its status (ADR-0001 rule 1, C4 §3.2).
/// Lab reservations (kind LAB, resource = lab.resources.id) and appointments (kind APPOINTMENT,
/// resource = office_hours.slots.id) both go through here, so there is one conflict rule and one state machine.
/// Rule violations are thrown as DomainException with the OpenAPI error code.
/// Implemented in Bookademic.Booking.Core (US-06 Mürsel, US-08 Mürsel, US-09 Sıla).
/// </summary>
public interface IBookingEngine
{
    /// <summary>Validates the interval, asks the IEligibilityPolicy for the kind, checks overlap, writes reservation + first history row.
    /// 400 INVALID_INTERVAL, 403 LAB_APPROVAL_REQUIRED / TRAINING_REQUIRED, 409 RESOURCE_IN_MAINTENANCE / SLOT_UNAVAILABLE. (US-06, US-18)</summary>
    Task<ReservationSnapshot> CreateAsync(CreateReservation command, CancellationToken ct = default);

    /// <summary>PENDING → APPROVED before the start time, otherwise 409 INVALID_STATE_TRANSITION. (US-08)</summary>
    Task<ReservationSnapshot> ApproveAsync(Guid reservationId, Guid changedBy, CancellationToken ct = default);

    /// <summary>PENDING → REJECTED with a reason of 5–500 characters. (US-08)</summary>
    Task<ReservationSnapshot> RejectAsync(Guid reservationId, Guid changedBy, string reason, CancellationToken ct = default);

    /// <summary>PENDING/APPROVED → CANCELLED before the start, otherwise 409 CANCELLATION_WINDOW_PASSED. (US-09, US-20 with DAY_CANCELLED)</summary>
    Task<ReservationSnapshot> CancelAsync(Guid reservationId, Guid changedBy, Cause cause, string? reason, CancellationToken ct = default);

    /// <summary>
    /// Every PENDING or APPROVED reservation of the resource that has not started yet → CANCELLED, each with its history
    /// row and a ReservationStatusChanged event. Returns how many were cancelled. Reservations that have already started
    /// are kept. Call it inside an IUnitOfWork so all of them are cancelled together or none. (US-16 maintenance)
    /// </summary>
    Task<int> CancelUpcomingAsync(Guid resourceId, Guid changedBy, Cause cause, string? reason, CancellationToken ct = default);

    /// <summary>APPROVED → CHECKED_IN for a LAB reservation: the device was handed over. 409 INVALID_STATE_TRANSITION for an
    /// appointment or from any other status. M3 verifies the handover code before it calls this. (US-15)</summary>
    Task<ReservationSnapshot> CheckInAsync(Guid reservationId, Guid changedBy, CancellationToken ct = default);

    /// <summary>APPROVED/CHECKED_IN → COMPLETED. (US-14 training, ADR-0003 auto-completion)</summary>
    Task<ReservationSnapshot> CompleteAsync(Guid reservationId, Guid changedBy, Cause cause, string? reason, CancellationToken ct = default);

    /// <summary>APPROVED → NO_SHOW for a LAB reservation that has started and was never checked in (ADR-0008).
    /// Called by the US-15 background job after the end time; 409 INVALID_STATE_TRANSITION for an appointment,
    /// before the start or from any other status. No notification is sent (ADR-0003 table).</summary>
    Task<ReservationSnapshot> MarkNoShowAsync(Guid reservationId, Guid changedBy, string? reason, CancellationToken ct = default);

    /// <summary>Null when the reservation does not exist.</summary>
    Task<ReservationSnapshot?> GetAsync(Guid reservationId, CancellationToken ct = default);

    /// <summary>True when the bookable resource (device, room or slot) has a PENDING, APPROVED or CHECKED_IN reservation. (US-18 "slot free")</summary>
    Task<bool> HasActiveReservationAsync(Guid resourceId, CancellationToken ct = default);

    /// <summary>Number of APPROVED reservations of the owner on the given resources (US-18 daily limit: the slots of one staff member on one day).</summary>
    Task<int> CountApprovedAsync(Guid ownerId, IReadOnlyCollection<Guid> resourceIds, CancellationToken ct = default);

    /// <summary>The resources among <paramref name="resourceIds"/> that have an active reservation overlapping [from, to). (US-12 availability filter)</summary>
    Task<IReadOnlySet<Guid>> FindBusyResourcesAsync(IReadOnlyCollection<Guid> resourceIds, DateTimeOffset from, DateTimeOffset to, CancellationToken ct = default);
}

public sealed record CreateReservation(
    ReservationKind Kind,
    Guid ResourceId,
    Guid OwnerId,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    string? Purpose,
    ReservationStatus InitialStatus); // LAB → PENDING, APPOINTMENT → APPROVED

public sealed record ReservationSnapshot(
    Guid Id,
    ReservationKind Kind,
    Guid ResourceId,
    Guid OwnerId,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    string? Purpose,
    ReservationStatus Status,
    DateTimeOffset CreatedAt);
