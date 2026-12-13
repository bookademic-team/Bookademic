# ADR 0004 – One Transaction Across Modules (Unit of Work)

| Field | Value |
|---|---|
| Status | Proposed (13 Dec 2026, in review in the #104 pull request; implemented in Sprint 3: backend skeleton #109; used by US-17, US-18, US-14 and US-20) |
| Date | 2026-12-13 |
| Decision owner (A) | Mürsel – Lead Software Architect |
| Consulted (C) | Emir (M4 Office Hours), Melih (M3 Lab), Mirac (QA, US-07/US-20) |
| Informed (I) | Mehmet (M1 Identity, DevOps), Sıla (SM) |
| Related work | US-14, US-17, US-18, US-20, [ADR-0001](0001-tech-stack.md), [ADR-0003](0003-notification-events-and-appointment-completion.md), [Database](../architecture/database.md), issue #104 |

## Context

ADR-0001 gives every module its own PostgreSQL schema and its own EF Core `DbContext`, and lets modules talk to each other only through `*.Contracts`. Every reservation and every appointment is written by M2 Booking Core (`IBookingEngine`), because the overlap rule lives there (`EXCLUDE` constraint on `booking.reservations`).

Several stories change two modules in one user action:

| Story | M4 / M3 change | M2 change |
|---|---|---|
| US-18 Book an appointment | `office_hours.appointments` row | `booking.reservations` row (`resource_id` = slot id) + history row |
| US-20 Cancel a day | marks the day's slots as cancelled | cancels every affected appointment (`Cause.DAY_CANCELLED`) |
| US-14 Record a training | `lab.training_authorizations` row | completes the `TRAINING` appointment |
| US-17 Define hours | schedule + generated slots | – (lock only, see below) |

With one `DbContext` per module, each `SaveChanges` would run in its own transaction. If the second write fails (for example 23P01 from the `EXCLUDE` constraint, or 23505 on `uq_training_authorizations_student_category`), the first write would stay in the database: an appointment without a reservation, or a completed training without an authorization. Notifications (ADR-0003) would also be sent for changes that were later undone.

## Decision

**All module `DbContext`s of one request share one database connection, and a request that changes more than one module runs inside one transaction opened by `IUnitOfWork`.**

```csharp
// Bookademic.SharedKernel.Persistence
public interface IUnitOfWork
{
    Task ExecuteAsync(Func<CancellationToken, Task> work, CancellationToken ct = default);
    Task<T> ExecuteAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken ct = default);
}

// M4, US-18
var reservation = await unitOfWork.ExecuteAsync(async ct =>
{
    var created = await booking.CreateAsync(command, ct);     // M2 through its contract
    db.Appointments.Add(new Appointment(created.Id, ...));    // M4
    await db.SaveChangesAsync(ct);
    return created;
}, ct);
```

1. **One connection per request scope.** `AddModuleDbContext<T>(schema)` registers every module context on the same scoped `NpgsqlConnection`. Each module still maps only its own schema; nothing in ADR-0001 changes.
2. **`ExecuteAsync` opens the transaction and enlists every module context** (`Database.UseTransactionAsync`). It commits when the delegate returns and rolls back when it throws, so either every module's rows are written or none are.
3. **Nested calls join the outer transaction.** `IBookingEngine` can be called with or without a unit of work: on its own, `SaveChanges` is its own transaction; inside `ExecuteAsync`, it joins the caller's transaction.
4. **Events are buffered until commit.** Inside `ExecuteAsync`, `IEventPublisher` keeps the events and delivers them only after a successful commit; after a rollback they are dropped (ADR-0003: "events are published after the database transaction commits").
5. **Serialising per-person rules with transaction-scoped advisory locks.** Rules that no constraint can express (a host's hours must not overlap, one appointment per day with the same host, one day cancellation at a time) take `pg_advisory_xact_lock(hashtextextended(<key>, 0))` as the first statement in the transaction. The lock is released automatically at commit or rollback.
6. **Database errors are translated inside the transaction.** 23P01 → `409 SLOT_UNAVAILABLE`, 23505 → the story's 409 code. The whole unit of work is rolled back, so the client never sees a half-written state.

## Consequences

**Positive**

- US-18, US-20 and US-14 are atomic: no orphan appointments, no completed trainings without an authorization.
- Modules stay separate: M4 and M3 call M2 only through `IBookingEngine`; the transaction is a SharedKernel concern, not a module dependency.
- Notifications are never sent for a rolled-back change.
- Tested in `UnitOfWorkTests` (commit, exception and database error roll back both modules; events after commit only; nesting) and in the US-18/US-20/US-14 integration tests.

**Negative and accepted**

- All modules must stay in the same PostgreSQL database. Splitting a module into its own service would need a different pattern (outbox, saga). This is consistent with the modular monolith of ADR-0001.
- Advisory-lock keys are strings agreed in code review; a typo would silently use a different lock. Each key is used in exactly one service and covered by a concurrency test.
- A long-running delegate holds the connection and the locks; the delegates are kept short (no e-mail, no HTTP calls inside).

## Alternatives considered

**One `DbContext` for all schemas.** Rejected. It would let every module read and write every table and break the module boundary that ArchUnitNET checks (ADR-0001, NFR-MAIN-03).

**`TransactionScope` / distributed transactions.** Rejected. Npgsql supports it, but it hides the connection handling, behaves differently with `async` code, and is harder to explain and test than an explicit transaction.

**Compensation (undo the first write if the second fails).** Rejected. It needs extra code per story, and a crash between the two writes still leaves an inconsistent state.

**Transactional outbox / saga.** Postponed. Only needed if modules are ever split into separate services.
