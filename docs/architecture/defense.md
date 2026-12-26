# Architectural Defense

| Field | Value |
|---|---|
| Release | `v1.0.0` (Final) |
| Owner | Mürsel – Lead Software Architect (issue #143) |
| Purpose | The main architectural decisions, why we made them, what they cost, and where the evidence is |
| Sources | [ADR-0001 … 0008](../adr/), [C4 model](c4.md), [UML](uml.md), [database](database.md), [test plan](../test-plan.md), [technical-debt report](../quality/technical-debt.md) |

## 1. The system in one minute

A project student needs two scarce resources: the instructor's time and the laboratory. In Bookademic both are the same thing: **a resource + a time slot**. One booking core (M2) handles every lab reservation and every appointment, so there is one conflict rule, one state machine and one history.

```mermaid
flowchart TB
    web["Web App<br/>React + Ant Design"] -->|"REST, OpenAPI, JWT"| api
    subgraph api["API – one process (.NET 10, modular monolith)"]
        m1["M1 Identity<br/>users, roles, notifications, reports"]
        m3["M3 Lab<br/>catalogue, approvals, trainings, maintenance"]
        m4["M4 Office Hours<br/>hours, slots, appointments"]
        m2["M2 Booking Core<br/>conflict check, state machine, history"]
        m3 -->|IBookingEngine| m2
        m4 -->|IBookingEngine| m2
        m2 -.->|"events after commit"| m1
        m3 -.->|events| m1
        m4 -.->|events| m1
    end
    api --> db[("PostgreSQL 17<br/>one schema per module")]
    m1 -->|SMTP| mail["Mailpit (development)"]
```

## 2. Decisions and trade-offs

| # | Decision | Why | What it costs | Rejected alternative |
|---|---|---|---|---|
| 1 | **Modular monolith** ([ADR-0001](../adr/0001-tech-stack.md)) | Six people, ten weeks, one `docker compose up`. Modules are separate projects and talk through contracts | Boundaries need discipline, so ArchUnitNET tests check them in CI. Modules cannot be scaled separately | Microservices: separate databases and distributed transactions for no benefit at this size |
| 2 | **Conflicts are prevented in the database** with `EXCLUDE USING gist` ([ADR-0001](../adr/0001-tech-stack.md)) | "Check, then write" in code can be passed by two requests at once. The constraint cannot be bypassed | Bound to PostgreSQL; integration tests need a real database (Testcontainers) | Locks in application code: must be repeated on every new code path |
| 3 | **Rules are plugged into the core** with `IEligibilityPolicy` (Strategy pattern) | M2 does not know lab approvals or trainings. A new resource type needs a new policy, not a change in M2 | One more level of indirection | `if` branches per resource type in M2 |
| 4 | **One transaction across modules** with `IUnitOfWork` ([ADR-0004](../adr/0004-shared-transaction-across-modules.md)) | An appointment and its reservation are written together or not at all | All modules stay in one database; splitting one out needs an outbox or a saga | Compensation: a crash between two writes leaves wrong data |
| 5 | **Events after commit** for notifications ([ADR-0003](../adr/0003-notification-events-and-appointment-completion.md)) | M2, M3 and M4 do not know how users are notified. Nothing is sent for a rolled-back change, and a request never waits for SMTP | Events and the e-mail queue are in memory: a crash can lose an e-mail. The in-app notification is the source of truth | Calling M1 directly from every module |
| 6 | **Stateless JWT**, 60 minutes ([ADR-0002](../adr/0002-authentication-with-jwt.md)) | Web and API have different origins; no session store, no CSRF | A role change is active after the next login; logout does not revoke a token | Cookie sessions; a refresh token was postponed |
| 7 | **Hand-written SQL files with checksums** ([ADR-0007](../adr/0007-hand-written-sql-schema-files.md)) | `EXCLUDE`, partial indexes and `CHECK` are plain SQL that everybody can review. A changed file stops the start-up | SQL and C# mapping can differ; every endpoint is tested against the real schema | EF Core migrations; Flyway |
| 8 | **Login limit per IP** ([ADR-0006](../adr/0006-login-rate-limiting.md)) | Slows down password guessing | Users behind one NAT share the limit; counters are per API instance | Locking the account: anybody could lock out a user |
| 9 | **`NO_SHOW` is its own status** ([ADR-0008](../adr/0008-no-show-status.md)) | "Never picked up" and "used and returned" are different facts for the usage report | Contract, schema and screens changed in the Final sprint | `COMPLETED` with a reason text (ADR-0005, replaced) |

Changing our mind is part of the record: ADR-0007 replaced the migrations of ADR-0001, and ADR-0008 replaced ADR-0005. The old decisions are still in the repository with the reason for the change.

## 3. The core guarantee: no double booking

```sql
CONSTRAINT no_overlapping_active_reservations EXCLUDE USING gist (
    resource_id WITH =,
    period      WITH &&
) WHERE (status IN ('PENDING', 'APPROVED', 'CHECKED_IN'))
```

`period` is a half-open interval `[start, end)`, so 10:00–11:00 and 11:00–12:00 do not overlap. A cancelled, rejected, completed or no-show reservation leaves the constraint, and the time is free again.

What happens when two students want the same oscilloscope at the same moment:

1. Both requests pass the eligibility check (approval and training) and the first overlap query, because nothing is committed yet.
2. Both insert. PostgreSQL lets one commit and rejects the other with SQLSTATE `23P01`.
3. The rejected student gets `409 SLOT_UNAVAILABLE` with a clear message, not a database error.

Two problems that our own tests and reviews found around this guarantee:

| Problem | Solution |
|---|---|
| With many parallel requests, inserts can wait for each other in a circle. PostgreSQL then cancels one with `40P01` (deadlock), which was a 500 | The engine returns the same 409 (#182). There was no double booking at any time |
| A reservation could slip in while maintenance of the same resource started | Both take one advisory lock per resource: maintenance alone, reservations shared, so students do not wait for each other (#174) |

**Evidence:** `ConcurrencyTests` sends 20 parallel requests: one succeeds, 19 get 409, and an SQL query finds no overlap.

## 4. Evidence for the quality goals

| Goal | How it is checked | Result |
|---|---|---|
| Correct under concurrency (NFR-REL-01) | `ConcurrencyTests`, `MaintenanceConcurrencyTests` on PostgreSQL 17 | Pass |
| Module boundaries (NFR-MAIN-03) | ArchUnitNET tests in CI | 0 violations |
| Tests (NFR-MAIN-02) | Unit, integration and architecture tests in CI; gate at 50 % | See the [Final Test Report](../test-plan.md#8-final-test-report) |
| Main journey (NFR-REL-08) | Playwright against `docker compose up --build` | See section 8.4 of the report |
| Code quality (NFR-MAIN-04) | SonarQube quality gate, `dotnet format`, warnings as errors, ESLint | See the [technical-debt report](../quality/technical-debt.md) |
| One command to start (NFR-PORT-01) | `docker compose up --build`, also used by the E2E job | Pass in CI |

## 5. Known limits

We know these limits and accept them for `v1.0.0`:

| Limit | Effect | Next step |
|---|---|---|
| The job that completes past office-hour and support appointments (ADR-0003, section 4) is not implemented | These appointments stay `APPROVED` after their end time | Same pattern as `NoShowJob` |
| The API does not return `hostName` and `studentName` (FR-M4-05, FR-M4-06) | Lists show a short id, for example "Student 00000000", instead of the name | An `IUserDirectory` contract in M1 that M3 and M4 use to look up names |
| A handover code issued just before maintenance starts stays valid until it expires (15 minutes by default) | The device could still be checked out in that time | Check maintenance at check-in too |
| E-mail queue and login counters are in memory | They are lost at a restart, and a second API instance would not share them | Outbox table; shared counters if there is more than one instance |
| 14 of 25 E2E scenarios are not automated | The rules are tested at integration level, not through the browser | Automate them after the release |
| No results of k6 load tests are recorded | NFR-PERF-01 is checked only inside a test process, the other performance goals are not measured | Run the k6 scripts |
| No TLS in the Compose setup | Development and demo only | Reverse proxy with HTTPS in production |

## 6. Questions we expect

**Why not microservices?** We would need separate databases and distributed transactions, and booking an appointment writes to two modules at once. The contracts between our modules are the place where the system could be split later.

**Is a check in the code not enough to prevent double booking?** No. Two requests can both read "free" before either of them writes. We keep the check for a fast, clear answer, and the constraint for the guarantee.

**Why does M2 not know the lab rules?** Then it would change with every new resource type. M2 calls the policy that is registered for the kind of reservation; M3 and M4 bring their own rules.

**What happens when the mail server is down?** The request succeeds and the in-app notification is stored. The e-mail is tried again after 5 seconds, 30 seconds and 2 minutes and is then logged as an error.

**What happens if two assistants decide on the same request?** The second update finds a changed row version (`xmin`) and gets 409. The first decision stays.

**Why is the token in `sessionStorage`?** It is gone when the tab is closed, which matters on shared lab computers. The risk is script injection; React escapes text, and the token lives for 60 minutes only.

**How do you know that nobody breaks the module boundaries?** A test fails in CI when a module references the internal project of another module.

**What would you do differently?** Run the end-to-end tests from the first sprint, and let one person raise the contract version, because it caused most of our merge conflicts.

## 7. Five-minute outline

| Minute | Topic | Show |
|---|---|---|
| 0–1 | Problem and idea: a resource + a time slot | Section 1 |
| 1–2 | Modular monolith and contracts | Diagram, `ModuleBoundaryTests` |
| 2–4 | No double booking: check, constraint, 409 | Section 3; reserve the same device and time twice, the second request gets 409 |
| 4–5 | Quality evidence and known limits | Sections 4 and 5 |

Before the demo, prepare a student who already has a lab approval and a training: a training can be recorded only after its slot has started (US-14).

For the demo, set `LOGIN_PERMIT_LIMIT=1000` in `.env`; otherwise the sixth login within a minute gets 429.
