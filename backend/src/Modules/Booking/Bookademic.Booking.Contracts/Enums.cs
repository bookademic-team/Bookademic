namespace Bookademic.Booking.Contracts;

// Enum member names are written exactly like the OpenAPI / database values on purpose,
// so JSON and the CHECK constraints need no mapping.

public enum ReservationKind { LAB, APPOINTMENT }

public enum ReservationStatus { PENDING, APPROVED, REJECTED, CANCELLED, CHECKED_IN, COMPLETED }

/// <summary>Why a status changed (ADR-0003). M3 and M4 pass it so M2 can publish it without knowing the reason.</summary>
public enum Cause { USER, MAINTENANCE, DAY_CANCELLED, REDIRECTED, AUTO_COMPLETED }
