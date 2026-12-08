namespace Bookademic.Booking.Contracts;

/// <summary>Published by M2 after every committed transition, including creation (From = null). ADR-0003.</summary>
public sealed record ReservationStatusChanged(
    Guid ReservationId,
    ReservationKind Kind,
    Guid ResourceId,
    Guid OwnerId,
    ReservationStatus? From,
    ReservationStatus To,
    Guid ChangedBy,
    Cause Cause,
    string? Reason,
    DateTimeOffset OccurredAt);
