# Test Plan and Quality Assurance Strategy

| Field | Value |
|---|---|
| Owner | Mirac – Quality Assurance & Test Automation Engineer |
| Version | Final (first version: Sprint 1, `v0.1.0-sprint1`); Sprint 3 results in [section 7](#7-sprint-3-test-report), Final results in [section 8](#8-final-test-report) |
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
| `A_deadlock_between_parallel_inserts_is_409_too` | Parallel overlapping inserts can wait for each other. PostgreSQL then cancels one with `40P01`; the engine returns the same `409 SLOT_UNAVAILABLE`, not a 500. | Pass (added in the Final sprint, #182) |
| `After_a_23P01_the_same_scope_can_create_another_reservation` | The engine stays usable after a constraint violation. | Pass |
| `Twenty_parallel_POSTs_for_the_same_interval_give_one_201_and_nineteen_409` | 20 students with valid approvals send `POST /api/v1/reservations` for the same device and interval at the same moment → exactly 1 × `201`, 19 × `409 SLOT_UNAVAILABLE`; an SQL check finds no overlapping active rows. | Pass |
| `Twenty_parallel_engine_calls_with_shifted_overlapping_intervals_leave_no_overlap` | 20 parallel engine calls with shifted, overlapping intervals → no two active reservations overlap in the database. | Pass |

The two-request case of the acceptance criterion is a special case of the 20-request test; the deterministic tests above show which layer rejects the losing request.

**Note (Final sprint, 24 December):** two of these tests have failed intermittently on `develop`. `Twenty_parallel_POSTs_for_the_same_interval_give_one_201_and_nineteen_409` failed once in Sprint 3 (7.6). `Twenty_parallel_engine_calls_with_shifted_overlapping_intervals_leave_no_overlap` failed three times in the Final sprint, most recently on `dde35e1` in the SonarQube workflow ([run 51632683753, attempt 1](https://github.com/bookademic-team/Bookademic/actions/runs/51632683753/attempts/1)); the re-run of the same commit passed. The cause of the three Final failures is a PostgreSQL deadlock, fixed by PR #182, see 8.7.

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

---

## 8. Final Test Report

| Field | Value |
|---|---|
| Issue | #142 |
| Code tested | `develop` at `515b107` (merge of PR #183), the last `develop` commit before this update; it contains every Must and Should story and all fixes |
| CI run | [CI #52018170928](https://github.com/bookademic-team/Bookademic/actions/runs/52018170928), 27 Dec 2026, 01:28 (Europe/Istanbul) |
| SonarQube run | [SonarQube #52018170944](https://github.com/bookademic-team/Bookademic/actions/runs/52018170944), same commit |
| Unit, integration and architecture results, coverage | Artifact [`backend-test-results`](https://github.com/bookademic-team/Bookademic/actions/runs/52018170928/artifacts/17939806272): `TestResults/**/*.trx`, `coverage/index.html` (kept for 90 days) |
| E2E results | Artifact [`playwright-report`](https://github.com/bookademic-team/Bookademic/actions/runs/52018170928/artifacts/17939700701): Playwright HTML report (kept for 90 days) |
| Result | **989 of 989 backend tests and 11 of 11 E2E tests passed, 0 failed, 0 skipped.** Coverage gate passed: 98.0 % line coverage. **14 of the 25 E2E scenarios are not automated yet** (8.4), and the intermittent `ConcurrencyTests` failure found in this sprint is fixed by PR #182 (8.7). |

After `515b107` only this report changed, so the code of `v1.0.0` is the code tested here.

### 8.1 Test runs

| Test suite | Level | Tests | Passed | Failed | Skipped | Duration | Sprint 3 |
|---|---|---:|---:|---:|---:|---:|---:|
| `Bookademic.Tests` | Unit | 546 | 546 | 0 | 0 | 1 s | 424 |
| `Bookademic.IntegrationTests` | Integration (PostgreSQL 17 in Testcontainers, `WebApplicationFactory`) | 437 | 437 | 0 | 0 | 12 s | 295 |
| `Bookademic.ArchitectureTests` | Architecture (module boundaries) | 6 | 6 | 0 | 0 | < 1 s | 6 |
| **Backend total** | | **989** | **989** | **0** | **0** | | **725** |
| `web/e2e` | E2E (Playwright, Chromium, `docker compose up --build`) | 11 | 11 | 0 | 0 | 2.2 min | – |

"Tests" counts every executed case: each `[InlineData]` row of a `[Theory]` is one test.

### 8.2 Coverage

The scope is the same as in 7.2: `Bookademic.Api` and the `*.Contracts` projects are excluded, and architecture tests are not counted. The web app has no unit tests, so there is no line coverage for `web/`; it is tested end to end (8.4).

| Measurement | Line coverage | Threshold | Result | Sprint 3 |
|---|---:|---:|---|---:|
| Unit + integration tests (CI gate, NFR-MAIN-02) | **98.0 %** (2,363 of 2,411 lines) | 50 % | Pass | 98.5 % |
| Unit tests only (informational, course requirement) | **68.2 %** (1,646 of 2,411 lines) | 50 % | Pass | 73.7 % |

| Module | Assembly | Unit + integration | Unit only |
|---|---|---:|---:|
| M1 Identity | `Bookademic.Identity` | 98.7 % | 90.4 % |
| M2 Booking Core | `Bookademic.Booking.Core` | 96.5 % | 58.8 % |
| M3 Lab | `Bookademic.Lab` | 99.8 % | 66.9 % |
| M4 Office Hours | `Bookademic.OfficeHours` | 99.3 % | 62.3 % |
| Shared kernel | `Bookademic.SharedKernel` | 93.0 % | 55.6 % |
| **Total** | 5 assemblies, 139 classes | **98.0 %** | **68.2 %** |

Branch coverage: 91.9 % (761 of 828) with unit and integration tests, 76.5 % (634 of 828) with unit tests only.

The CI log of the run gives the gate value (98.01 %). The unit-only, per-module and branch values come from a local run of the same commit with the same commands and settings; its merged line coverage is also 98.01 %.

Unit-only coverage is lower than in Sprint 3 because the code grew by 710 lines and much of the new code (controllers, transactions, background jobs) is tested at integration level. The lowest class is `NoShowJob` (42.1 % with all tests): the tests call the no-show service directly, not the timer loop of the job.

### 8.3 Results per user story

All listed tests passed in the run above. The Must stories keep the tests of table 7.3; the second table below lists only what the Final sprint added or changed.

**Should stories (Final sprint)**

| Story | Unit test classes | Integration test classes | Error codes asserted | E2E | Result |
|---|---|---|---|---|---|
| US-03 Assign roles to staff | `RoleAssignmentServiceTests` | `AdminUsersTests` | `FORBIDDEN`, `NOT_FOUND`, `UNAUTHORIZED`, `VALIDATION_ERROR` | 2 of 2 passed | Pass |
| US-05 Usage report | `UsageReportServiceTests` | `UsageReportTests` | `VALIDATION_ERROR`; 401 and 403 by status | 0 of 3 automated | Pass (backend), E2E open |
| US-10 Weekly calendar | `CalendarServiceTests` | `CalendarEndpointTests` | `INVALID_INTERVAL`, `VALIDATION_ERROR`; 401 by status | 1 of 1 passed | Pass |
| US-15 Handover code and return | `HandoverCodeTests` | `HandoverEndpointTests` | `INVALID_HANDOVER_CODE`, `INVALID_STATE_TRANSITION`, `RESOURCE_IN_MAINTENANCE`, `FORBIDDEN`, `NOT_FOUND`, `VALIDATION_ERROR` | 3 of 3 passed | Pass |
| US-16 Device maintenance | `ResourceMaintenanceTests` | `MaintenanceEndpointTests`, `MaintenanceConcurrencyTests` | `RESOURCE_IN_MAINTENANCE`, `FORBIDDEN`, `NOT_FOUND`, `VALIDATION_ERROR` | 0 of 4 automated | Pass (backend), E2E open |
| US-21 Redirect an appointment | `RedirectServiceTests` | `RedirectEndpointTests` | `NO_AVAILABLE_SLOT`, `INVALID_STATE_TRANSITION`, `FORBIDDEN`, `VALIDATION_ERROR`; 404 by status | 2 of 2 passed | Pass |
| US-22 Help appointment | `AppointmentServiceTests` | `HelpAppointmentEndpointTests` | `FORBIDDEN`, `VALIDATION_ERROR` | 2 of 2 passed | Pass |
| US-23 E-mail notifications | `NotificationEmailTests` | `EmailNotificationsTests` | – (delivery, retry and SMTP failure) | 0 of 2 automated | Pass (backend), E2E open |

**Must stories and cross-cutting changes in the Final sprint**

| Story / change | Tests added or extended | E2E | Result |
|---|---|---|---|
| US-02 Login rate limit (#141, ADR-0006) | `LoginRateLimitTests`: 6th attempt in a minute → 429 `TOO_MANY_REQUESTS` | Login is used by every scenario | Pass |
| US-06, US-08 Eligibility on the last day, no approval after start, expiry of old requests (#160) | `PendingExpiryJobTests`, `ReservationApprovalTests`, `ReservationsEndpointTests`, `LabEligibilityPolicyTests` | E2E-MVP-01 steps 5–6 | Pass |
| `NO_SHOW` status (#152, ADR-0008) | `BookingEngineNoShowTests`, `ReservationNoShowTests`, `HandoverEndpointTests` | – (background job) | Pass |
| US-17 Slots end at the semester end (#154) | `SlotGeneratorTests`, `OfficeHourServiceTests`, `OfficeHoursEndpointTests` | E2E-MVP-01 step 1 | Pass |
| Enum values only by name (#163) | `EnumBindingTests` | – | Pass |
| US-07 Deadlock between parallel inserts → 409 (#182) | `ConcurrencyTests` (2 new tests) | – | Pass |
| US-20 `cancelled` in the slot list (#178) | `DayCancellationEndpointTests` | – | Pass |
| US-13, US-14, US-18 (no rule change) | Table 7.3 | E2E-MVP-01 steps 2–4 | Pass |

### 8.4 E2E results

The scenarios are defined in [e2e-scenarios.md](test/e2e-scenarios.md) (#138). They run in CI on every pull request and every push to `develop` (job "E2E (Playwright)"), on a new database, one worker, without retries.

| Scenario | Story | Result | Duration |
|---|---|---|---:|
| E2E-MVP-01 From office hour to an approved lab reservation (setup project) | US-06, US-08, US-13, US-14, US-17, US-18 | Pass | 1.4 min |
| E2E-03-01 Admin gives a new user a staff role | US-03 | Pass | 5.1 s |
| E2E-03-02 Only an admin can assign roles | US-03 | Pass | 3.1 s |
| E2E-10-01 All my bookings in one list | US-10 | Pass | 2.9 s |
| E2E-15-01 Check-out with a code and return | US-15 | Pass | 4.0 s |
| E2E-15-02 Wrong code | US-15 | Pass | 3.9 s |
| E2E-15-03 Code only for an approved reservation | US-15 | Pass | 2.9 s |
| E2E-21-01 Instructor redirects to a support hour | US-21 | Pass | 7.5 s |
| E2E-21-02 No free slot | US-21 | Pass | 4.8 s |
| E2E-22-01 Student asks for help with an approved reservation | US-22 | Pass | 7.6 s |
| E2E-22-02 Only for my own approved or checked-in reservation | US-22 | Pass | 2.5 s |

**Not automated: 14 of 25 scenarios.** They have not been run, so they have no E2E result. The rules behind them are tested at integration level:

| Scenarios | Story | Covered below the UI by |
|---|---|---|
| E2E-MVP-02, E2E-MVP-03 | US-06 | `ReservationsEndpointTests` (`LAB_APPROVAL_REQUIRED`, `SLOT_UNAVAILABLE`) |
| E2E-MVP-04 | US-02 | Role → 403 cases of the endpoint tests; the 403 page itself is checked by E2E-03-02 |
| E2E-MVP-05 | US-12 | `ResourceSearchEndpointTests` |
| E2E-MVP-06 | US-20 | `DayCancellationEndpointTests`, `NotificationsTests` |
| E2E-05-01 … E2E-05-03 | US-05 | `UsageReportTests` |
| E2E-16-01 … E2E-16-04 | US-16 | `MaintenanceEndpointTests` |
| E2E-23-01, E2E-23-02 | US-23 | `EmailNotificationsTests` (one e-mail on approval; unreachable SMTP server does not undo the approval) |

Main journey stability (NFR-REL-08): E2E-MVP-01 failed in two attempts of the `develop` run of `6d4f725` ([51433717260](https://github.com/bookademic-team/Bookademic/actions/runs/51433717260), 23 December), both times because of the test and not the application: the training hours of the setup would have crossed midnight (Istanbul), and a select list was still open (fixed in #170). Since then the E2E job has passed in 14 of the 15 completed `develop` runs, up to `515b107`. The run of `c411918` ([52006684152](https://github.com/bookademic-team/Bookademic/actions/runs/52006684152), 26 December, 23:49) failed because of the same midnight limit (8.7); the next run passed.

### 8.5 Static analysis (SonarQube Cloud)

Result of the analysis of `515b107`, from the check runs on the commit. The findings and the technical-debt plan are in [technical-debt.md](quality/technical-debt.md).

| Measure | [Backend](https://sonarcloud.io/dashboard?id=bookademic-team_Bookademic&branch=develop) | [Web](https://sonarcloud.io/dashboard?id=bookademic-team_Bookademic-web&branch=develop) |
|---|---|---|
| Quality gate | Passed | Passed |
| New issues | 7 | 0 |
| Security hotspots | 0 | 0 |
| Coverage on new code | 93.6 % | Not measured |
| Duplication on new code | 0.0 % | 0.0 % |

### 8.6 NFR checks in the Final sprint

The checks of table 7.5 ran again in this run and passed. New or changed:

| NFR | Check | Result |
|---|---|---|
| NFR-SEC-06 | `HandoverCodeTests`, `HandoverEndpointTests`: only the hash is stored, single use, expiry, invalid after 5 wrong attempts | Pass |
| NFR-SEC-07 | SonarQube quality gate, 0 security hotspots | Gate passed; vulnerabilities, see [technical-debt.md](quality/technical-debt.md) |
| NFR-SEC-08 | `LoginRateLimitTests` | Pass |
| NFR-REL-06 | `NotificationEmailTests` (retries after 5 s, 30 s and 2 min, then logged as an error), `EmailNotificationsTests` (unreachable SMTP server) | Pass |
| NFR-REL-08 | E2E-MVP-01: 12 consecutive green runs on `develop`, then one failure at the midnight limit, no retries (8.4). 5xx responses are not counted by the test. | Pass (runs) |
| NFR-USE-03 | Playwright: 403 page (E2E-03-02), wrong code (E2E-15-02), no free slot (E2E-21-02). The empty-list state is not automated (E2E-MVP-05). | Partly |
| NFR-MAIN-01 | `Bookademic.Booking.Core` coverage ≥ 50 %: 96.5 % with all tests, 58.8 % with unit tests only | Pass |
| NFR-MAIN-02 | Backend coverage ≥ 50 % | Pass (98.0 %) |
| NFR-MAIN-04 | SonarQube quality gate, duplication on new code 0.0 % | Pass |
| NFR-MAIN-05 | `dotnet format --verify-no-changes`, warnings as errors (#114), ESLint | Pass |
| NFR-PRIV-02 | `CalendarEndpointTests.Another_students_bookings_are_never_returned`, `NotificationsTests.List_is_only_the_callers_newest_first_and_unreadOnly_filters` | Pass |

No result is recorded in the repository for these checks of section 6: NFR-PERF-01 … 04 with k6 (the in-process check of NFR-PERF-01 in 7.5 still passes), NFR-PERF-05, NFR-PERF-06 and NFR-USE-04 (Lighthouse), NFR-SEC-02 (only the wrong-key case is tested, in `JwtTokenIssuerTests`), NFR-SEC-04 (marker password), NFR-REL-07, NFR-USE-01, NFR-USE-02, NFR-USE-05, NFR-MAIN-06 (Spectral), NFR-PORT-01 … 04, NFR-PORT-05 (only Chromium runs), NFR-PORT-06 and NFR-PRIV-04 (log assertion).

### 8.7 Open points

- **Resolved: intermittent failure in the conflict engine (US-07).** `ConcurrencyTests.Twenty_parallel_engine_calls_with_shifted_overlapping_intervals_leave_no_overlap` failed three times on `develop` in the Final sprint: in the CI runs of `ba52f86` ([51135261480](https://github.com/bookademic-team/Bookademic/actions/runs/51135261480)) and `5eead2d` ([51582592484](https://github.com/bookademic-team/Bookademic/actions/runs/51582592484)), and in the SonarQube run of `dde35e1` ([51632683753, attempt 1](https://github.com/bookademic-team/Bookademic/actions/runs/51632683753/attempts/1)), which passed when it was run again. All three logs show the same cause: PostgreSQL ends one of the parallel inserts with SQLSTATE `40P01` (deadlock detected), and `BookingEngine.CreateAsync` translated only `23P01` into `409 SLOT_UNAVAILABLE`. The rejected insert writes nothing, so there was no double booking, but the caller got a 500 instead of a 409. PR #182 (merged on 26 December) also translates `40P01` into `409 SLOT_UNAVAILABLE` and adds the test `A_deadlock_between_parallel_inserts_is_409_too`.
- **Resolved: booking training hours in the web app (US-14, US-18).** The *Book appointment* page did not offer training hours, so a student could not book a training there. The demo rehearsal found it; it is fixed by PR #180 (merged on 24 December). E2E-MVP-01 still books the training slot through the API, so this step has no automated UI check.
- **E2E runs shortly before midnight.** The setup project cannot create its training hours when they would cross midnight (Istanbul); the run has to be repeated after 00:00.
- **E2E coverage.** 14 scenarios are not automated (8.4). E2E-23-02 needs a stopped `mailpit` container, so it needs its own CI job or a recorded manual check.
- **Release commit.** CI runs again on `main` after the merge of the release pull request (#187); that run is the last check before the tag `v1.0.0` (#145).
