# ADR 0008 – Separate `NO_SHOW` Status for Lab Reservations That Are Never Picked Up

| Field | Value |
|---|---|
| Status | Accepted (Final sprint) |
| Date | 2026-12-22 |
| Decision owner (A) | Mürsel – Lead Software Architect |
| Consulted (C) | Mirac (US-15 job, QA), Sıla (US-05 usage report), Emir (calendar and status labels), Melih (PO, M3 Lab) |
| Informed (I) | Mehmet |
| Supersedes | [ADR-0005](0005-no-show-lab-reservations.md) (no-show recorded as `COMPLETED` + history reason) |
| Related work | US-15, US-05, US-06, US-08, [ADR-0003](0003-notification-events-and-appointment-completion.md), [ADR-0007](0007-hand-written-sql-schema-files.md), [UML state machine](../architecture/uml.md#3-state-machine-reservation-lifecycle) |

## Context

ADR-0005 closed an `APPROVED` lab reservation that was never checked in as `COMPLETED` and marked the no-show only in its history row. It listed a separate status as the better record and rejected it only to avoid a contract change in Sprint 3.

In the Final sprint three pieces of work need the difference between "returned" and "never picked up":

- **US-05 usage report (Sıla):** used time and no-shows are separate columns. With ADR-0005 the report had to read the last history row of every reservation and compare its reason text.
- **Screens (Emir, Sıla):** "My reservations", the calendar and the lab request list show a status tag. A no-show shown as `COMPLETED` tells the student the opposite of what happened.
- **US-15 job (Mirac):** the job that closes reservations is written now, so the rule can still change without migrating data. No production data exists yet.

## Decision

**A new final status `NO_SHOW`. An `APPROVED` lab reservation that has started and was never checked in moves `APPROVED → NO_SHOW` through a new engine method `IBookingEngine.MarkNoShowAsync`.**

1. **State machine (FR-M2-08).** One new transition, `APPROVED → NO_SHOW`. `NO_SHOW` is final like `REJECTED`, `CANCELLED` and `COMPLETED`. It is **not** an active status, so it leaves the partial `EXCLUDE` constraint and the device is free again for that time.
2. **Engine method.** `MarkNoShowAsync(reservationId, changedBy, reason)`: 404 if missing, 409 `INVALID_STATE_TRANSITION` for an appointment, before `startsAt`, or from any status other than `APPROVED`. It uses the same transition path as approve/cancel: history row in the same `SaveChanges`, optimistic concurrency on `xmin`, `ReservationStatusChanged` after commit. The default reason is `"No-show: not checked in"`.
3. **Who calls it.** The US-15 job (Mirac), every 5 minutes, for `kind = LAB`, `status = APPROVED`, `ends_at < now() − 15 minutes`. `changedBy` is the research assistant who approved the request (from the `PENDING → APPROVED` history row), so it is always a real user (same reason as ADR-0003). The event carries `Cause.AUTO_COMPLETED` (closed by the system job). There is no REST endpoint for a manual no-show in this sprint.
4. **No notification.** The ADR-0003 table gives no notification for `NO_SHOW` (as for completion). `NotificationRules` already returns `null` for every status it does not list; a test row fixes this.
5. **Schema.** `booking/002_add_no_show_status.sql` replaces the two `CHECK` constraints (`ck_reservations_status`, `ck_status_changes_to_status`). `001` is not edited (ADR-0007 rule 3). `varchar(12)` already fits the value.
6. **Contract.** OpenAPI `ReservationStatus` gets `NO_SHOW`. This is an additive change: clients that do not know it show the raw value.
7. **Appointments are not affected.** ADR-0003 still completes `OFFICE_HOUR` and `SUPPORT` appointments after their end time. A missed appointment is not tracked in this project.

## Consequences

**Positive**

- The status says what happened. The usage report counts `status = 'NO_SHOW'` with a plain `WHERE`, without reading history rows or comparing text.
- Lists and calendars can show "No-show" with its own colour.
- `COMPLETED` again means only "used and finished".

**Negative and accepted**

- The contract, the `CHECK` constraints, the UML state machine and every status-to-colour map change. The web maps are updated in the same PR. Mirac's job and Sıla's report build on this PR, so it is merged first.
- Every `IBookingEngine` implementation, including the test fakes, needs the new method. They are updated in the same PR.

## Alternatives considered

**Keep ADR-0005 (`COMPLETED` + history reason).** Rejected for the reasons in Context. The report and the screens would both need the history row.

**`NO_SHOW` as a `Cause` only.** Rejected. `Cause` exists only in the event and is not stored, so the report could not see it.

**A manual "mark as no-show" button for the research assistant.** Not now. The job covers the case, and an endpoint would need its own role and time rules. It can be added later on the same engine method.
