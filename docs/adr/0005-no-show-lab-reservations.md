# ADR 0005 – Lab Reservations That Are Never Picked Up (No-Show)

| Field | Value |
|---|---|
| Status | **Superseded by [ADR-0008](0008-no-show-status.md)** (22 December 2026: separate `NO_SHOW` status). Originally accepted in the review of PR #133 |
| Date | 2026-12-13 |
| Decision owner (A) | Mürsel – Lead Software Architect |
| Consulted (C) | Mirac (US-15 owner, QA), Melih (PO, M3 Lab), Mehmet (US-04/US-05) |
| Informed (I) | Emir, Sıla |
| Related work | US-06, US-08, US-15, US-05 (usage report), [ADR-0003](0003-notification-events-and-appointment-completion.md) §4, [UML state machine](../architecture/uml.md), issue #104 |

## Context

A lab reservation moves `PENDING → APPROVED` (US-08), then `APPROVED → CHECKED_IN` when the research assistant hands the device over with the check-out code, and `CHECKED_IN → COMPLETED` when it is returned (US-15). ADR-0003 §4 left one case open: what happens to an `APPROVED` reservation whose student never comes to pick the device up?

If nothing happens, the reservation stays `APPROVED` forever:

- "My reservations" and the research assistant's list show old reservations as if they were still upcoming.
- The usage report (US-05) counts them as used time.
- The status no longer says what really happened.

The `EXCLUDE` constraint is not a problem: it only compares overlapping time ranges, and a past range never overlaps a new request in the future.

## Decision

**After its end time, an `APPROVED` lab reservation that was never checked in is closed automatically as `COMPLETED` with `Cause.AUTO_COMPLETED` and the reason `"No-show: not checked in"`.**

1. **Same job as ADR-0003.** The completion job (every 5 minutes) also selects `kind = LAB`, `status = APPROVED`, `ends_at < now() − 15 minutes` and calls `IBookingEngine.CompleteAsync(id, changedBy: <research assistant who approved it>, cause: AUTO_COMPLETED, reason: "No-show: not checked in")`. `changedBy` is read from the `PENDING → APPROVED` row of `booking.status_changes`, so it is always a real user (same reason as in ADR-0003).
2. **No new status, no contract change.** `APPROVED → COMPLETED` is already an allowed transition (FR-M2-08), and `Cause` already has `AUTO_COMPLETED`.
3. **The no-show stays visible.** The history row (`GET /reservations/{id}/history`) has `cause = AUTO_COMPLETED` and the reason. The usage report counts a reservation as a no-show when its last change has this cause and reason, so used time and no-shows can be reported separately.
4. **No notification.** ADR-0003 already maps completion (`To = COMPLETED`) to no notification.
5. **`CHECKED_IN` reservations are not touched.** A device that was handed over is completed only on return (US-15); an overdue return is a separate topic (US-15 follow-up).
6. **Sprint 3:** US-15 (check-in/return) is planned for the Final, so there is no check-in yet and the job is not enabled. This ADR fixes the rule now so that US-15 and the report are built on it.

## Consequences

**Positive**

- Lists and reports show real final states; nothing stays `APPROVED` after it has passed.
- Smallest possible change: reuses the ADR-0003 job, the existing transition and the existing `Cause` value.
- The decision is testable with the fake clock (`TimeProvider`) like the appointment job.

**Negative and accepted**

- `COMPLETED` means both "returned" and "no-show"; the difference is in the history row, not in the status. Screens that need it must read the history or the report.
- The 15-minute grace period is a fixed value in code (configurable later if needed).

## Alternatives considered

**New status `NO_SHOW`.** The most precise record, but it changes the OpenAPI `ReservationStatus` enum, the `ck_reservations_status` CHECK constraint, the UML state machine, the transition table (FR-M2-08) and every screen that shows a status. Rejected for now; it can be introduced later without losing data, because every no-show is already marked by its history row.

**Leave it `APPROVED`.** Rejected: lists and the usage report would be wrong (see Context).

**Set it to `CANCELLED`.** Rejected. `CANCELLED` means somebody cancelled before the start (US-09, US-16, US-20); using it here would mix two different events and would trigger the cancellation notification rules of ADR-0003.
