# Test Plan and Quality Assurance Strategy

| Field | Value |
|---|---|
| Owner | Mirac – Quality Assurance & Test Automation Engineer |
| Version | Sprint 3 (first version: Sprint 1, `v0.1.0-sprint1`); Sprint 3 results in [section 7](#7-sprint-3-test-report) |
| Related | [NFR specification](sprint2/nfr.md) (#66), [OpenAPI v0.2.3](api/openapi.yaml), [ADR-0001](adr/0001-tech-stack.md), [ADR-0002](adr/0002-authentication-with-jwt.md), [ADR-0003](adr/0003-notification-events-and-appointment-completion.md), [Database schema](architecture/database.md) |

## 1. Overview and Quality Objectives
This test plan defines the verification and validation strategy for the Bookademic modular monolith core. The target release scope focuses on scheduling consistency, appointment lifecycle integrity, and catalog search precision across the four components `M1 Identity`, `M2 Booking Core`, `M3 Lab` and `M4 Office Hours`. Measurable quality targets are defined in [nfr.md](sprint2/nfr.md); section 6 maps each of them to a test.

Quality objectives:
- 0 critical or blocking defects in core interval reservation logic.
- 100% specification conformance against the OpenAPI v0.2.3 contract.
- Automated regression suite coverage on domain logic and state transitions: CI enforces ≥ 50% line coverage (course requirement, ADR-0001); team target 80% on domain logic.
- Concurrency safety validated at the database engine level (PostgreSQL EXCLUDE constraints).

---

## 2. Test Scope Matrix

| Target ID | Scope / Focus | Level | Automated / Manual | Tooling |
|---|---|---|---|---|
| US-01 / US-02 | Institutional registration (US-01), JWT authentication & role-based route guards (US-02) | Integration | Automated | xUnit, Testcontainers, WebApplicationFactory |
| US-06 | Lab device reservation: 400 `INVALID_INTERVAL` for end before start or start in the past (v0.2.3), 409 overlap with pending/approved/checked-in, 403 LAB_APPROVAL_REQUIRED / TRAINING_REQUIRED | Integration | Automated | xUnit, PostgreSQL Testcontainers |
| US-07 | Interval exclusion lock & state-machine lifecycle (Double-booking engine & access rules) | Architecture / Integration | Automated | PostgreSQL Testcontainers |
| US-09 | Cancellation before start only (otherwise 409); someone else's booking → 403; status `CANCELLED` frees the interval immediately | Integration | Automated | xUnit, PostgreSQL Testcontainers |
| US-11 / US-12 | Catalog querying, equipment availability, interval filtering | Unit / Integration | Automated | xUnit, PostgreSQL Testcontainers |
| US-14 | Device training authorization & in-app notification to the approving instructor (US-04) | Integration | Automated | xUnit, WebApplicationFactory |
| US-15 | Handover: 6-digit single-use code for an `APPROVED` reservation; verify → `CHECKED_IN`; second use, wrong or expired code → 400 `INVALID_HANDOVER_CODE`; return → `COMPLETED`; wrong state → 409 | Unit / Integration | Automated | xUnit, PostgreSQL Testcontainers |
| US-17 | Staff appointment slot declaration & conflict prevention | Integration / Concurrency | Automated | xUnit, Parallel Task runners |
| US-18 | Appointment booking with topic note (10-500 chars), daily limit 409, slot start in the past → 400 `INVALID_INTERVAL` (v0.2.3) | Integration | Automated | xUnit, PostgreSQL Testcontainers |
| US-20 | Office-hour day cancellation: `SECRETARY`/`ADMIN`/host only (others 403); reason 5–500 chars; all appointments of the day `CANCELLED` in one transaction; one `OFFICE_HOUR_CANCELLED` notification per affected student and no `RESERVATION_CANCELLED` (ADR-0003) | Integration | Automated | xUnit, PostgreSQL Testcontainers |
| US-23 | Status-change e-mail via SMTP | Integration | Automated | xUnit, Mailpit container |
| Web UI | Critical user flows (Login -> Reserve -> Confirmation) | E2E | Automated | Playwright |

---

## 3. Boundary Value Analysis (BVA) & Edge Cases

### 3.1 Interval and Temporal Boundaries (US-06, US-07, US-17)
- Exact adjacent slots: Slot A `[10:00, 10:30)` and Slot B `[10:30, 11:00)` must not trigger 409 conflict.
- Partial overlap: Slot A `[10:00, 10:30)` and Slot B `[10:15, 10:45)` must trigger 409 Conflict with Problem Details RFC 9457 schema.
- Enclosing interval: Slot A `[09:00, 12:00)` attempting reservation on Slot B `[10:00, 11:00)` must fail immediately.
- Identical interval: Slot A `[10:00, 11:00)` and Slot B `[10:00, 11:00)` must trigger 409.
- Released interval: after Slot A is `CANCELLED`, `REJECTED` or `COMPLETED`, the same interval can be booked again (201).
- Empty or reversed interval: `endsAt = startsAt` or `endsAt < startsAt` must reject with 400 `INVALID_INTERVAL`.
- Past start (OpenAPI v0.2.3): `startsAt = now − 1 min` must reject with 400 `INVALID_INTERVAL`; `startsAt = now + 1 min` must be accepted. The same rule applies to booking a slot whose start has passed (US-18).

### 3.1a Date boundaries in Europe/Istanbul (US-13, US-20)
Timestamps are stored in UTC and dates are interpreted in Europe/Istanbul (UTC+3). Each date rule is tested at 23:59, 00:00 and 02:59 Istanbul time, where the UTC date is still the previous day:
- Lab approval `expiresOn` = today is active; `expiresOn` = yesterday is not active and is rejected on creation (400).
- Day cancellation for today cancels only the appointments whose start is on that Istanbul date.

### 3.1b Handover code boundaries (US-15)
- Code format: `000000` and `999999` are valid formats; 5 or 7 digits and non-digits reject with 400 (schema pattern `^[0-9]{6}$`).
- Single use: first correct use → 200 `CHECKED_IN`; second use of the same code → 400.
- Expiry: code used one second after `expiresAt` → 400 `INVALID_HANDOVER_CODE`.
- Wrong attempts: 5th wrong attempt invalidates the code (NFR-SEC-06, pending contract update).

### 3.2 Appointment Subject Field Boundaries (US-18)
- Minimum valid length: 10 characters (Must accept with 201 Created).
- Below minimum boundary: 9 characters (Must reject with 400 Validation Error).
- Maximum valid length: 500 characters (Must accept with 201 Created).
- Above boundary limit: 501 characters (Must reject with 400 Validation Error).
- Null or whitespace-only strings: Must reject with 400 Validation Error.

### 3.3 Pagination and Filtering Boundaries (US-11 / US-12)
- Zero matches: Valid filter criteria returning zero items must return 200 OK with empty array `[]` (not 404 or null).
- Database volume baseline: Catalog search queries evaluated on a populated baseline of 500 items to maintain p95 latency < 200 ms.

---

### 3.4 Office-hour day cancellation (US-20)
- Reason length: 4 characters → 400; 5 and 500 characters → 200; 501 characters → 400.
- Day with 0 appointments → 200 with `cancelledAppointments = 0`, `notifiedStudents = 0`.
- Day with 3 appointments of 3 students → 3 appointments `CANCELLED`, 3 `OFFICE_HOUR_CANCELLED` notifications.
- Already `CANCELLED` or `COMPLETED` appointments on that day are not changed and not counted.
- Callers: `SECRETARY`, `ADMIN`, the schedule host → 200; another `INSTRUCTOR`, a `STUDENT` → 403; unknown `scheduleId` → 404.

---

## 4. Test Environments and Tooling Stack

- **Unit & Integration Framework:** xUnit (.NET 10)
- **Code Coverage & Thresholds:** Coverlet (CI enforces ≥ 50% line coverage (course requirement, ADR-0001); team target 80% on domain logic)
- **Database Isolation:** Testcontainers running PostgreSQL 17 to validate native range exclusion constraints (`btree_gist` / `tstzrange`)
- **Notification Stubbing:** Mailpit local SMTP test server to verify asynchronous email dispatch without external network calls
- **Static Analysis & Linting:** SonarQube quality gate enforcement on CI
- **End-to-End Testing:** Playwright (Chromium headless; Firefox and WebKit for NFR-PORT-05) against local Docker Compose environment
- **Performance Testing:** k6 (`grafana/k6` container) against the compose stack with 500 seeded records (NFR-PERF-01..04)
- **Contract Checks:** Spectral lint on `openapi.yaml`; response validation against the contract schema in integration tests (NFR-MAIN-06)
- **Architecture Tests:** ArchUnitNET in `Bookademic.ArchitectureTests` (NFR-MAIN-03)
- **Accessibility & Front-end Performance:** Lighthouse CI on SCR-01, SCR-04, SCR-07 (NFR-USE-04, NFR-PERF-06)

**Test projects (resolves the ADR-0001 open points, to be confirmed by Mürsel in review):**
- `Bookademic.Tests` – unit tests of all modules; M2 Booking Core tests in the `Booking` folder so that NFR-MAIN-01 can be measured with a coverage filter on `Bookademic.Booking.Core`.
- `Bookademic.IntegrationTests` – Testcontainers (PostgreSQL 17, Mailpit).
- `Bookademic.ArchitectureTests` – ArchUnitNET rules.
- The 50% coverage gate applies to the backend. Front-end unit tests (Vitest + React Testing Library) are added only for `src/api/client.js` and form validation; the Web App is covered mainly by Playwright.

---

## 5. Peer Review & QA Exit Criteria

A Pull Request is certified for merge into `develop` only when:
1. Associated acceptance criteria match the scenario specifications defined above.
2. At least one designated peer review approval is recorded in GitHub.
3. Automated unit and containerized integration test suites pass with zero failures.
4. OpenAPI schemas reflect all updated request/response contracts and RFC 9457 error structures.

---

## 6. NFR Verification Matrix

Every NFR in [nfr.md](sprint2/nfr.md) is verified by at least one test or check below. "Sprint" is the sprint in which the check first runs.

| NFR | Test / check | Level | Tool | Sprint |
|---|---|---|---|---|
| NFR-PERF-01 | `perf/catalog.js`: `GET /resources` with combined filters, p95 < 200 ms on 500 records | Performance | k6 | Final |
| NFR-PERF-02 | `perf/reservation.js`: `POST /reservations`, 50% free / 50% taken intervals, p95 < 200 ms | Performance | k6 | Final |
| NFR-PERF-03 | `perf/read-views.js`: calendar, unread notifications, incoming appointments, p95 < 200 ms | Performance | k6 | Final |
| NFR-PERF-04 | `perf/reservation.js` approve scenario with `mailpit` stopped | Performance | k6 | Final |
| NFR-PERF-05 | Day cancellation with 12 appointments, timing assertion < 500 ms | Integration | xUnit, Testcontainers | 3 |
| NFR-PERF-06 | Lighthouse desktop performance ≥ 80 on SCR-01, SCR-04, SCR-07 | E2E | Lighthouse CI | Final |
| NFR-SEC-01 | Enumerate all 35 operations from `openapi.yaml`; 33 protected ones return 401 without a token | Integration | xUnit, WebApplicationFactory | 3 |
| NFR-SEC-02 | No / malformed / expired / wrong-signature / wrong-audience token → 401 | Integration | xUnit | 3 |
| NFR-SEC-03 | Role × operation matrix and "someone else's record" cases → 403 | Integration | xUnit (data-driven) | 3 |
| NFR-SEC-04 | Marker password not found in `identity.users`, logs or responses | Integration | xUnit, Testcontainers | 3 |
| NFR-SEC-05 | Unknown e-mail and wrong password give identical 401 bodies | Integration | xUnit | 3 |
| NFR-SEC-06 | Handover code cases in §3.1b | Unit / Integration | xUnit | 3 |
| NFR-SEC-07 | SonarQube quality gate: 0 Blocker/Critical vulnerabilities, 0 unreviewed hotspots | Static | SonarQube | 3 |
| NFR-SEC-08 | 6th login in 1 minute → 429 (`LoginRateLimitTests`) | Integration | xUnit | Final |
| NFR-REL-01 | 20 parallel `POST /reservations` for one interval → 1 × 201, 19 × 409; SQL check for overlapping active rows | Integration / Concurrency | xUnit, Testcontainers | 3 |
| NFR-REL-02 | Boundary cases §3.1 (conflict engine unit tests + API tests) | Unit / Integration | xUnit | 3 |
| NFR-REL-03 | Shared `AssertProblemDetails` helper on every 4xx/5xx response | Integration | xUnit | 3 |
| NFR-REL-04 | One `status_changes` row per transition; forced rollback publishes no event | Integration | xUnit, Testcontainers | 3 |
| NFR-REL-05 | Failure injected during day cancellation → no appointment or slot changed | Integration | xUnit, Testcontainers | 3 |
| NFR-REL-06 | Status change with Mailpit stopped → 200/201, notification row, 3 retries logged | Integration | xUnit, Testcontainers | 3 |
| NFR-REL-07 | Scripted `docker compose down` / `up`; row counts equal; `api` healthy ≤ 60 s | System | Shell script | Final |
| NFR-REL-08 | Playwright main journey SCR-01 → SCR-08, 3 consecutive green runs | E2E | Playwright | 3 |
| NFR-USE-01 | Usability test, 5 students, success ≥ 4/5, median ≤ 2 min | Manual | Figma prototype, MVP | 2, 3 |
| NFR-USE-02 | Click count SCR-08 → approved request ≤ 3 | Manual | Figma prototype, MVP | 2, 3 |
| NFR-USE-03 | Error-state checklist (ui-screens.md §8); Playwright 403 / 409 / empty-list tests | Manual / E2E | Figma, Playwright | 2, 3 |
| NFR-USE-04 | Lighthouse accessibility ≥ 90; keyboard-only booking form | E2E / Manual | Lighthouse CI | Final |
| NFR-USE-05 | SUS questionnaire ≥ 68 | Manual | Questionnaire | Final |
| NFR-MAIN-01 | Coverage of `Bookademic.Booking.Core` ≥ 50% (US-07), CI fails below | Unit | coverlet | 3 |
| NFR-MAIN-02 | Backend coverage ≥ 50%, CI fails below (EN-04) | Unit / Integration | coverlet, ReportGenerator | 3 |
| NFR-MAIN-03 | ArchUnitNET module-boundary rules | Architecture | ArchUnitNET | 3 |
| NFR-MAIN-04 | SonarQube rating A, duplication < 3%, debt ratio < 5% on new code | Static | SonarQube | Final |
| NFR-MAIN-05 | `dotnet format --verify-no-changes`, ESLint | Static | CI | 3 |
| NFR-MAIN-06 | Spectral lint; contract response validation in integration tests | Contract | Spectral, xUnit | 3 |
| NFR-PORT-01 | Clean-machine release checklist: `cp .env.example .env`, `docker compose up` | System | Manual checklist | 3 |
| NFR-PORT-02 | Timed start-up (first build ≤ 5 min, cached ≤ 60 s) | System | Manual checklist | Final |
| NFR-PORT-03 | Start-up confirmed on Windows, macOS and Linux team machines | System | Manual checklist | Final |
| NFR-PORT-04 | `.env.example` covers every variable used in `docker-compose.yml` | Static | CI script | 3 |
| NFR-PORT-05 | Main journey in Chromium, Firefox, WebKit at 1280 × 720 | E2E | Playwright | Final |
| NFR-PORT-06 | Licence reports for .NET and npm dependencies | Static | dotnet-project-licenses, license-checker | Final |
| NFR-PRIV-01 | Schema review; `User` responses contain only `id`, `email`, `fullName`, `role` | Review / Integration | database.md, xUnit | 2, 3 |
| NFR-PRIV-02 | Two-student isolation tests on calendar, notifications, appointments | Integration | xUnit | 3 |
| NFR-PRIV-03 | Seed data generated by script; PR review checklist | Review | PR checklist | 3 |
| NFR-PRIV-04 | Decode issued JWT (allowed claims only); log assertion for secrets | Unit / Integration | xUnit | 3 |

---

## 7. Sprint 3 Test Report

| Field | Value |
|---|---|
| Issue | #106 |
| Code tested | `d19c16c`: PR #131 (unit tests) on top of `develop` at `e46a77b`, which includes PR #123 (US-20) and PR #124 (US-08) |
| CI run | [CI #49133549254](https://github.com/bookademic-team/Bookademic/actions/runs/49133549254), job "Backend (build, test, coverage)", 13 Dec 2026, 19:21 (Europe/Istanbul) |
| Test results and coverage report | Artifact `backend-test-results` of the run above: `TestResults/**/*.trx` and `coverage/index.html` (kept for 90 days) |
| Result | **725 of 725 tests passed, 0 failed, 0 skipped.** Coverage gate passed; unit-only coverage 73.7 %. |

The numbers below come from that run. Every push to `develop` and every pull request runs the same pipeline (EN-04, `.github/workflows/ci.yml`), so a later run on `develop` replaces these numbers.

### 7.1 Test runs

| Test project | Level | Tests | Passed | Failed | Skipped | Duration |
|---|---|---:|---:|---:|---:|---:|
| `Bookademic.Tests` | Unit | 424 | 424 | 0 | 0 | 2 s |
| `Bookademic.IntegrationTests` | Integration (PostgreSQL 17 in Testcontainers, `WebApplicationFactory`) | 295 | 295 | 0 | 0 | 9 s |
| `Bookademic.ArchitectureTests` | Architecture (module boundaries) | 6 | 6 | 0 | 0 | < 1 s |
| **Total** | | **725** | **725** | **0** | **0** | |

"Tests" counts every executed case: each `[InlineData]` row of a `[Theory]` is one test.

### 7.2 Coverage

Line coverage is measured with coverlet and merged with ReportGenerator. Excluded from the measurement: the API host `Bookademic.Api` (start-up and wiring only) and the `*.Contracts` projects (interfaces, records, enums), see `.github/coverlet.runsettings`. Architecture tests run but are not counted.

| Measurement | Line coverage | Threshold | Result |
|---|---:|---:|---|
| Unit + integration tests (CI gate, NFR-MAIN-02) | **98.5 %** (1,676 of 1,701 lines) | 50 % | Pass |
| Unit tests only (informational, course requirement) | **73.7 %** (1,254 of 1,701 lines) | 50 % | Pass |

Coverage per module (from the run summary of the same run):

| Module | Assembly | Unit + integration | Unit only |
|---|---|---:|---:|
| M1 Identity | `Bookademic.Identity` | 100 % | 89.8 % |
| M2 Booking Core | `Bookademic.Booking.Core` | 99.6 % | 67.5 % |
| M3 Lab | `Bookademic.Lab` | 99.7 % | 85.8 % |
| M4 Office Hours | `Bookademic.OfficeHours` | 99.5 % | 69.3 % |
| Shared kernel | `Bookademic.SharedKernel` | 92.8 % | 54.4 % |
| **Total** | 5 assemblies, 98 classes | **98.5 %** (1,676 of 1,701 lines) | **73.7 %** (1,254 of 1,701 lines) |

Branch coverage: 92.1 % (565 of 613) with unit and integration tests, 78.3 % (480 of 613) with unit tests only.

**Finding closed:** the first Sprint 3 run (`872ba10`) showed 42.6 % unit-only line coverage, below the course requirement of "at least 50 percent unit-test coverage". PR #131 added unit tests for the services of M2, M3 and M4 with the EF Core InMemory provider (`BookingInMemoryTests`, `ResourceServiceTests`, `ResourceSearchServiceTests`, `LabApprovalServiceTests`, `TrainingServiceTests`, `OfficeHourServiceTests`, `AppointmentServiceTests`, `DailyAppointmentLimitPolicyTests`, `AppointmentLookupAndDayCancellationTests`). Unit-only line coverage is now 73.7 %, so both the CI gate (unit + integration, ADR-0001, EN-04) and the course requirement (unit tests only) are met. PostgreSQL-specific behaviour (EXCLUDE constraint, transactions, concurrency) stays covered by the integration tests.

NFR-MAIN-01 asks for at least 50 % coverage of `Bookademic.Booking.Core` (M2, US-07): 99.6 % with unit and integration tests and 67.5 % with unit tests only (pass).

### 7.3 Results per user story

All listed tests passed in the run above. "Error codes" are the RFC 9457 `code` values (OpenAPI v0.2.3) that the tests assert; `401 UNAUTHORIZED` without a token is also checked for every API route by `HealthAndErrorTests`.

| Story | Unit test classes | Integration test classes | Error codes asserted | Result |
|---|---|---|---|---|
| US-01 Register with school e-mail | `RegistrationServiceTests`, `EmailDomainPolicyTests` | `RegisterTests` | `EMAIL_DOMAIN_NOT_ALLOWED`, `EMAIL_ALREADY_REGISTERED`, `VALIDATION_ERROR` | Pass |
| US-02 Log in, role screens | `LoginServiceTests`, `JwtTokenIssuerTests`, `DemoUsersSeedTests` | `LoginTests` | `UNAUTHORIZED`, `VALIDATION_ERROR` | Pass |
| US-04 In-app notifications | `NotificationRulesTests`, `NotificationMessagesTests`, `NotificationHandlerTests`, `NotificationServiceTests` | `NotificationsTests` | Notification types `RESERVATION_APPROVED`, `RESERVATION_REJECTED`, `TRAINING_GRANTED`, `APPOINTMENT_REDIRECTED`, `OFFICE_HOUR_CANCELLED` | Pass |
| US-06 Reserve a lab device | `BookingEngineCreateTests`, `BookingInMemoryTests`, `ReservationRulesTests`, `LabEligibilityPolicyTests` | `ReservationsEndpointTests` | `INVALID_INTERVAL`, `SLOT_UNAVAILABLE`, `LAB_APPROVAL_REQUIRED`, `TRAINING_REQUIRED`, `RESOURCE_IN_MAINTENANCE`, `NOT_FOUND`, `FORBIDDEN`, `VALIDATION_ERROR` | Pass |
| US-07 Conflict engine and access rules | `ReservationRulesTests`, `EligibilityMatrixTests` | `ConflictMatrixTests`, `ExcludeConstraintTests`, `ConcurrencyTests` | `INVALID_INTERVAL`, `SLOT_UNAVAILABLE`, `LAB_APPROVAL_REQUIRED`, `TRAINING_REQUIRED`, SQLSTATE `23P01` | Pass (see 7.4) |
| US-08 Approve / reject lab requests | `ReservationTransitionTests`, `BookingInMemoryTests` | `ReservationApprovalTests` | `INVALID_STATE_TRANSITION`, `FORBIDDEN`, `NOT_FOUND`, `VALIDATION_ERROR` | Pass |
| US-09 Cancel own reservation or appointment | `BookingEngineCancelTests`, `BookingInMemoryTests` | `ReservationCancelTests` | `CANCELLATION_WINDOW_PASSED`, `INVALID_STATE_TRANSITION`, `FORBIDDEN`, `NOT_FOUND`, `VALIDATION_ERROR` | Pass |
| US-11 Add and edit devices and rooms | `ResourceTests`, `ResourceServiceTests` | `ResourcesEndpointTests` | `DUPLICATE_SERIAL_NUMBER`, `FORBIDDEN`, `NOT_FOUND`, `UNAUTHORIZED`, `VALIDATION_ERROR` | Pass |
| US-12 Filter the catalogue | `ResourceSearchTests`, `ResourceSearchServiceTests` | `ResourceSearchEndpointTests` | `INVALID_INTERVAL`, `UNAUTHORIZED`, `VALIDATION_ERROR` | Pass |
| US-13 Grant lab access approval | `LabApprovalTests`, `LabApprovalServiceTests` | `LabApprovalsEndpointTests` | `FORBIDDEN`, `NOT_FOUND`, `UNAUTHORIZED`, `VALIDATION_ERROR` | Pass |
| US-14 Record device training | `TrainingTests`, `TrainingServiceTests` | `TrainingAuthorizationsEndpointTests` | `NOT_A_TRAINING_APPOINTMENT`, `TRAINING_ALREADY_GRANTED`, `INVALID_STATE_TRANSITION`, `FORBIDDEN`, `NOT_FOUND`, `UNAUTHORIZED`, `VALIDATION_ERROR` | Pass |
| US-17 Define weekly hours | `OfficeHourScheduleTests`, `OfficeHourServiceTests` | `OfficeHoursEndpointTests` | `SCHEDULE_OVERLAP`, `INVALID_INTERVAL`, `FORBIDDEN`, `VALIDATION_ERROR` | Pass |
| US-18 Book an appointment with a topic | `AppointmentRulesTests`, `AppointmentServiceTests`, `DailyAppointmentLimitPolicyTests` | `AppointmentsEndpointTests` | `DAILY_APPOINTMENT_LIMIT`, `SLOT_UNAVAILABLE`, `INVALID_INTERVAL`, `FORBIDDEN`, `NOT_FOUND`, `VALIDATION_ERROR` | Pass |
| US-19 Today's appointments | `IncomingAppointmentsTests`, `AppointmentServiceTests` | `IncomingAppointmentsEndpointTests` | `FORBIDDEN`, `VALIDATION_ERROR` | Pass |
| US-20 Cancel an office hour for one day | `DayCancellationRulesTests`, `AppointmentLookupAndDayCancellationTests` | `DayCancellationEndpointTests`, `UnitOfWorkTests` | `FORBIDDEN`, `NOT_FOUND`, `UNAUTHORIZED`, `VALIDATION_ERROR` | Pass |
| Cross-cutting | `SharedKernelTests`, `EventPublisherTests`, `SqlScriptNamesTests` | `HealthAndErrorTests`, `SqlScriptRunnerTests`, `UnitOfWorkTests` | `UNAUTHORIZED` on every route, `NOT_FOUND` for unknown routes, status → code mapping | Pass |

Boundary cases from section 3 that are covered by name:
- §3.1 intervals: `ConflictMatrixTests.New_interval_against_an_active_10_to_11` (identical, partial left/right, nested, enclosing, same start, same end, one-minute overlap → 409; back-to-back before/after and a one-minute gap → no conflict), `An_active_reservation_blocks_the_interval` (`PENDING`, `APPROVED`, `CHECKED_IN`), `A_released_interval_can_be_booked_again` (`CANCELLED`, `REJECTED`, `COMPLETED`), `ReservationRulesTests` (end not after start, start one tick in the past → 400 `INVALID_INTERVAL`; start one minute in the future → valid).
- §3.4 day cancellation: `DayCancellationEndpointTests` (3 appointments of 3 students, only `APPROVED` and not started are counted, empty day and second cancellation → 0 / 0, reason 5 and 500 characters → 200, 501 → 400, date before today → 400, secretary and admin → 200, unknown schedule → 404, no token → 401).

### 7.4 US-07: concurrency test

Acceptance criterion: two concurrent requests for the same interval → exactly one succeeds (Testcontainers). `ConcurrencyTests` (integration, PostgreSQL 17 Testcontainer) checks both layers of the conflict engine:

| Test | What it shows | Result |
|---|---|---|
| `Insert_blocked_by_an_uncommitted_overlap_gets_409_from_the_constraint` | Another transaction holds an uncommitted overlapping row. The engine's first check cannot see it, its INSERT waits on the `EXCLUDE` constraint, and after the other transaction commits it fails with SQLSTATE `23P01` → `409 SLOT_UNAVAILABLE`. The test waits until PostgreSQL reports the engine as blocked, so the 409 can only come from the constraint. | Pass |
| `Insert_waits_and_succeeds_when_the_overlapping_transaction_rolls_back` | Same set-up, the other transaction rolls back → the waiting INSERT succeeds. | Pass |
| `A_deadlock_between_parallel_inserts_is_409_too` | Parallel overlapping inserts can wait for each other. PostgreSQL then cancels one with `40P01`; the engine returns the same `409 SLOT_UNAVAILABLE`, not a 500. | Added in Sprint 4 |
| `After_a_23P01_the_same_scope_can_create_another_reservation` | The engine stays usable after a constraint violation. | Pass |
| `Twenty_parallel_POSTs_for_the_same_interval_give_one_201_and_nineteen_409` | 20 students with valid approvals send `POST /api/v1/reservations` for the same device and interval at the same moment → exactly 1 × `201`, 19 × `409 SLOT_UNAVAILABLE`; an SQL check finds no overlapping active rows. | Pass |
| `Twenty_parallel_engine_calls_with_shifted_overlapping_intervals_leave_no_overlap` | 20 parallel engine calls with shifted, overlapping intervals → no two active reservations overlap in the database. | Pass |

The two-request case of the acceptance criterion is a special case of the 20-request test; the deterministic tests above show which layer rejects the losing request.

`ExcludeConstraintTests` checks the constraint itself (created by the SQL file; overlap → `23P01`; back-to-back, cancelled and other-resource rows do not conflict). `EligibilityMatrixTests.Only_one_of_the_16_combinations_is_allowed` covers every combination of resource exists / in maintenance / lab approval / training.

### 7.5 NFR checks run in Sprint 3

| NFR | Check in Sprint 3 | Result |
|---|---|---|
| NFR-REL-01 | `ConcurrencyTests`: 20 parallel requests → 1 × 201, 19 × 409, SQL overlap check | Pass |
| NFR-REL-02 | `ConflictMatrixTests`, `ReservationRulesTests` (boundary cases §3.1) | Pass |
| NFR-REL-03 | 4xx responses in the endpoint tests are checked with a `ShouldBeProblem` helper (`application/problem+json` and the expected `code`); `HealthAndErrorTests` for 401 and 404. The helper is still one copy per test class, not one shared helper as planned in section 6. | Pass |
| NFR-REL-04 | `UnitOfWorkTests.Events_are_delivered_after_commit_and_never_after_rollback` | Pass |
| NFR-REL-05 | `UnitOfWorkTests` (exception and database error roll back both modules); `DayCancellationEndpointTests.A_date_before_today_is_400_and_nothing_changes` | Pass |
| NFR-SEC-01 | `HealthAndErrorTests.Without_a_token_every_api_route_is_401_problem_json_with_UNAUTHORIZED` | Pass |
| NFR-SEC-03 | Role and "someone else's record" → 403 cases in the endpoint tests of every story (table 7.3) | Pass |
| NFR-SEC-05 | `LoginTests.Wrong_password_and_unknown_email_are_the_same_401_UNAUTHORIZED` | Pass |
| NFR-PERF-01 (early check) | `ResourceSearchEndpointTests.With_500_resources_the_combined_filter_has_p95_under_200_ms`: 500 resources, combined type + category + availability filter, 3 warm-up and 20 measured requests, p95 < 200 ms. In-process check in CI; the k6 measurement against the compose stack stays in the Final sprint (section 6). | Pass |
| NFR-MAIN-01 | M2 `Bookademic.Booking.Core` coverage ≥ 50 % (7.2) | Pass: 99.6 % with unit + integration, 67.5 % with unit tests only |
| NFR-MAIN-02 | Backend coverage ≥ 50 %, CI fails below (EN-04) | Pass (98.5 % merged, 73.7 % unit only) |
| NFR-MAIN-03 | `ModuleBoundaryTests` (ArchUnitNET rules: no module uses another module's internal project; `*.Contracts` depend on nothing of ours; Lab and Office Hours use M2 only through `IBookingEngine`) | Pass |

Checks from section 6 that are planned for Sprint 3 but have no automated test yet, moved to the Final sprint: NFR-PERF-05 (timing assertion for day cancellation), NFR-SEC-02 (expired / wrong-signature / wrong-audience tokens), NFR-SEC-04 (password marker search), NFR-SEC-06 (handover code, US-15 not in Sprint 3), NFR-SEC-07 and NFR-MAIN-04 (SonarQube), NFR-REL-06 (Mailpit stopped, US-23 not in Sprint 3), NFR-REL-08 and NFR-USE-03 (Playwright, no E2E suite yet), NFR-MAIN-05 (`dotnet format`, #114), NFR-MAIN-06 (Spectral), NFR-PORT-04, NFR-PRIV-02 and NFR-PRIV-04.

### 7.6 Open points

- The `develop` run after PR #124 ([49131128180](https://github.com/bookademic-team/Bookademic/actions/runs/49131128180)) failed once in `ConcurrencyTests.Twenty_parallel_POSTs_for_the_same_interval_give_one_201_and_nineteen_409` (0 of the expected 19 responses were 409). The same test passed in the runs before and after it, including the run above. The likely cause is the timing of the parallel requests on the CI runner; it is followed up under US-07 (#11).
- The web app has lint and build in CI but no automated tests yet (no Vitest or Playwright suite); the end-to-end report is a Final-sprint deliverable.
- The CI log shows 6 compiler warnings (nullable reference warnings in `IncomingAppointmentsEndpointTests`). They do not fail the build; #114 (warnings as errors) will address them.

