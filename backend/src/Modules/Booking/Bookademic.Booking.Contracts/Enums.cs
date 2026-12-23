namespace Bookademic.Booking.Contracts;

// Enum member names are written exactly like the OpenAPI / database values on purpose,
// so JSON and the CHECK constraints need no mapping.

public enum ReservationKind { LAB, APPOINTMENT }

/// <summary>FR-M2-08 states. NO_SHOW (ADR-0008): an APPROVED lab reservation whose device was never picked up.</summary>
public enum ReservationStatus { PENDING, APPROVED, REJECTED, CANCELLED, CHECKED_IN, COMPLETED, NO_SHOW }

/// <summary>Why a status changed (ADR-0003). M3 and M4 pass it so M2 can publish it without knowing the reason.</summary>
/// EXPIRED: a PENDING lab request whose start time passed before anyone approved or rejected it (US-08, PendingExpiryJob).
public enum Cause { USER, MAINTENANCE, DAY_CANCELLED, REDIRECTED, AUTO_COMPLETED, EXPIRED }
