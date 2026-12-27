# Bookademic

**A project support platform for university departments.** Bookademic manages, in a single flow, the two scarce resources a project student needs: the instructor's time and the laboratory.

> SENG 321 – Software Engineering Project · Fall 2026 · Current sprint: **Final** (release `v1.0.0`; previous release `v0.3.0-sprint3`)

[![CI](https://github.com/bookademic-team/Bookademic/actions/workflows/ci.yml/badge.svg?branch=develop)](https://github.com/bookademic-team/Bookademic/actions/workflows/ci.yml?query=branch%3Adevelop)

---

## The problem

Office hours and lab equipment are booked manually and are disconnected from each other: students queue at the instructor's door, the same oscilloscope can be given to two teams, expensive devices are used without training, and the instructor's approval for lab use lives in an e-mail that the lab staff cannot see. See the [Project Proposal](docs/sprint1/proposal.md) for the full problem statement and evidence.

## How Bookademic solves it

Everything is modelled as **a resource + a time slot**, handled by one shared booking core. The two domains are connected through the student's project journey:

1. The student books an **office-hour appointment** with a topic note.
2. In the meeting, the instructor grants **lab access approval** for a device category.
3. The student completes a **device training** with a research assistant and is authorised for that category.
4. The student **reserves the device**; overlapping requests are rejected (`409`).
5. The research assistant **approves** the request and hands over the device.

If an instructor cannot come in, the department secretary cancels the office hours and affected students are notified in the app.

### Actors

| Actor | Main goals |
|---|---|
| Student | Book office hours, get lab approval and training, reserve devices |
| Instructor | Define office hours, see topics in advance, grant lab approval |
| Research Assistant | Run support and training hours, manage the device catalogue and lab requests |
| Department Secretary | Cancel office hours, view usage reports |
| Admin | Manage users and roles |

## Architecture

Bookademic is a **modular monolith** with four modules ([ADR-0001](docs/adr/0001-tech-stack.md)):

| Module | Responsibility |
|---|---|
| M1 – Identity | Registration, login (JWT), 5 roles (RBAC), in-app notifications, usage reports |
| M2 – Booking Core | Shared conflict check, reservation state machine, status history |
| M3 – Lab | Device/room catalogue, lab approval, training authorisation, handover, maintenance |
| M4 – Office Hours | Office, support and training hours; appointments; cancellation and redirection |

M3 and M4 never implement their own conflict logic; every lab reservation and every appointment is an M2 reservation. Double booking is prevented at database level with a PostgreSQL `EXCLUDE` constraint, so it cannot happen even under concurrent requests.

## Tech stack

| Layer | Choice |
|---|---|
| Backend | .NET 10 (LTS), ASP.NET Core Web API, EF Core 10 |
| Database | PostgreSQL 17 |
| Frontend | React, Vite, JavaScript, Ant Design, React Router |
| API contract | OpenAPI 3.1 – [`docs/api/openapi.yaml`](docs/api/openapi.yaml) (single source of truth) |
| E-mail (dev) | Mailpit |
| Tests | xUnit, coverlet, Testcontainers, ArchUnitNET, Playwright |
| Quality and delivery | GitHub Actions, SonarQube, Docker Compose |

## Getting started

**Prerequisite:** Docker with Docker Compose v2. Nothing else is needed on the host.

```bash
git clone https://github.com/bookademic-team/Bookademic.git
cd Bookademic
cp .env.example .env        # optional: the defaults in docker-compose.yml already work
docker compose up --build
```

The first build downloads the .NET SDK and npm packages and takes a few minutes; later starts are fast. At startup the API creates the database tables from the SQL files of every module and loads the synthetic demo data (see [Demo users](#demo-users)).

| Service | URL | Notes |
|---|---|---|
| Web app | http://localhost:5173 | Vite + React + Ant Design |
| API | http://localhost:8080/api/v1 | Contract: [`docs/api/openapi.yaml`](docs/api/openapi.yaml) |
| API health | http://localhost:8080/health | Returns `Healthy` |
| Mailpit (dev inbox) | http://localhost:8025 | SMTP on port `1025` |
| PostgreSQL | `localhost:5432` | Database, user and password `bookademic` |

**Settings (`.env`).** `docker-compose.yml` reads `POSTGRES_USER`, `POSTGRES_PASSWORD`, `POSTGRES_DB`, `JWT_SIGNING_KEY` and `LOGIN_PERMIT_LIMIT` from `.env`; every variable is listed with a development default in [`.env.example`](.env.example). These are development values only: never commit a real `.env` file or a real key. All variables are described in the [deployment view](docs/architecture/deployment.md#3-environment-variables).

**Useful commands**

```bash
docker compose up -d db        # only the database, e.g. to run the API with dotnet run
docker compose logs -f api     # follow the API log
docker compose down            # stop everything, keep the data
docker compose down -v         # stop and delete the database volume (fresh database on next start)
```

If a port is already in use on your machine (for example a local PostgreSQL on 5432), stop that program or change the left side of the port mapping in `docker-compose.yml`.

**Running without Docker.** The backend and the web app can also be run directly for development: see the [backend README](backend/README.md#run-it) (`dotnet run`, needs the .NET 10 SDK) and the [web README](web/README.md#run) (`npm run dev`, needs Node.js 22).

**Working against the contract only:** the API can be mocked from the OpenAPI file with Prism.

```bash
npx @stoplight/prism-cli mock docs/api/openapi.yaml
```

The contract can also be viewed in [Swagger Editor](https://editor.swagger.io/) by pasting `docs/api/openapi.yaml`.

## Demo users

`docker compose up` loads one synthetic account per role (seed file `backend/src/Modules/Identity/Bookademic.Identity/Persistence/Seed/001_demo_users.sql`). All names and e-mail addresses are invented (KVKK): every address starts with `demo.` so it cannot belong to a real person. The seed data is loaded only in Development and Docker Compose, never in the tests.

**Password for every demo account: `Demo1234!`**

| Role | E-mail | Name |
|---|---|---|
| Student | `demo.student1@ankarabilim.edu.tr` | Deniz Demo |
| Student | `demo.student2@ankarabilim.edu.tr` | Ece Örnek |
| Instructor | `demo.instructor1@ankarabilim.edu.tr` | Kaan Hoca |
| Research Assistant | `demo.assistant1@ankarabilim.edu.tr` | Selin Asistan |
| Department Secretary | `demo.secretary1@ankarabilim.edu.tr` | Mert Sekreter |
| Admin | `demo.admin@ankarabilim.edu.tr` | Admin Demo |

New students can also register themselves at `/register` with an address of the school domain (`@ankarabilim.edu.tr`, setting `Identity:AllowedEmailDomains`); they get the Student role. An admin can give a registered user another role at `/admin/users` (US-03); the user logs in again to use it.

## Demo journey (Sprint 3 MVP)

The MVP is the demo journey of the [refined backlog](docs/sprint2/backlog.md#mvp-and-sprint-plan). Open http://localhost:5173, log in as the user in the "Who" column and use the screen in the "Screen" column. Log out to switch users.

**Before you start:** the lab needs at least one device. If the catalogue is empty, log in as the research assistant and add one at `/resources/manage` (US-11), and remember its category.

| Step | Story | Who | Screen | What to do |
|---|---|---|---|---|
| 1 | [US-17](https://github.com/bookademic-team/Bookademic/issues/21) Define hours | Instructor; Research Assistant | `/office-hours/weekly` | The instructor defines weekly **office hours**. The research assistant defines **training hours** for the device category. The system generates the slots; overlapping hours of the same person → 409. |
| 2 | [US-18](https://github.com/bookademic-team/Bookademic/issues/22) Book appointment | Student | `/office-hours/book` | Book a slot of the instructor's office hours with a topic note (10–500 characters). The appointment is approved immediately. |
| 3 | [US-13](https://github.com/bookademic-team/Bookademic/issues/17) Lab access approval | Instructor | `/lab-approvals` | Pick the day of the appointment, then **Grant lab approval** on the student's office-hour appointment: device category and end date. |
| 4 | [US-14](https://github.com/bookademic-team/Bookademic/issues/18) Training authorization | Student, then Research Assistant | `/office-hours/book`, `/trainings` | The student books a slot of the training hours. After the training, the research assistant picks that day and clicks **Record training completed**; the student is authorized for the category until the end of the semester. The approving instructor gets a notification. |
| 5 | [US-06](https://github.com/bookademic-team/Bookademic/issues/10) Reserve a device | Student | `/lab/reserve` | Reserve a time slot for the device; the reservation is `PENDING`. Without approval or training → 403; an overlapping request → 409 `SLOT_UNAVAILABLE`. |
| 6 | [US-08](https://github.com/bookademic-team/Bookademic/issues/12) Approve the request | Research Assistant | `/lab/requests` | Approve (or reject with a reason) the pending request. The student gets a notification. |
| + | [US-20](https://github.com/bookademic-team/Bookademic/issues/24) Cancel a day | Department Secretary | `/office-hours/cancellations` | Cancel the instructor's office hours for a day with a reason. The appointments of that day are cancelled and the affected students are notified. |
| + | [US-21](https://github.com/bookademic-team/Bookademic/issues/25) Redirect to an assistant | Instructor | `/office-hours/today` | On an approved office-hour appointment that has not started, click **Redirect to assistant**, pick a research assistant's support hours and a free slot. The old appointment becomes `CANCELLED`, a new one with the same topic is created and the student is notified; a slot taken in the meantime → 409 `NO_AVAILABLE_SLOT`. |
| + | [US-12](https://github.com/bookademic-team/Bookademic/issues/16) Filter the catalog | Student | `/lab` | Filter devices and rooms by type, category and a time interval. With an interval, only resources that are free for the whole interval and not under maintenance are shown. Useful before step 5. |
| + | [US-09](https://github.com/bookademic-team/Bookademic/issues/13) Cancel a booking | Student | `/my-reservations` | Cancel your own pending or approved lab reservation or appointment before it starts, with an optional reason. The interval is free again at once; after the start → 409 `CANCELLATION_WINDOW_PASSED`. |
| + | [US-10](https://github.com/bookademic-team/Bookademic/issues/14) Weekly calendar | Student | `/calendar` | See your appointments, trainings and lab reservations of the selected week in one list, in time order, with type and status. Only your own bookings are shown. |
| + | [US-04](https://github.com/bookademic-team/Bookademic/issues/8) Notifications | Every user | `/notifications` | See the in-app notifications of steps 4, 6 and US-20, newest first. |

The screens and their owners are listed in the [web README](web/README.md#screens-and-owners). The same steps can be tried directly against the API: log in with `POST /api/v1/auth/login`, then send the returned token as `Authorization: Bearer <token>`.

### Final stories in the demo

The Final sprint added these steps to the journey. They were all walked through on `develop` with an empty database in the [demo rehearsal of 24 December](docs/meetings/2026-12-24-demo-rehearsal.md); the acceptance scenarios are in [`docs/test/e2e-scenarios.md`](docs/test/e2e-scenarios.md).

| Step | Story | Who | Screen | What to do |
|---|---|---|---|---|
| F1 | [US-15](https://github.com/bookademic-team/Bookademic/issues/19) Handover and return | Research Assistant | `/lab/requests` | On an approved reservation, **Hand over** → **Generate code** → enter the 6-digit code → **Check out**; the reservation is `CHECKED_IN`. After use, **Record return**; it is `COMPLETED`. A wrong code is rejected; after 5 wrong attempts the code is blocked and a new one is generated. |
| F2 | [US-22](https://github.com/bookademic-team/Bookademic/issues/26) Help appointment | Student | `/my-reservations` | On an approved or checked-in lab reservation, **Get help**, pick a free slot of a research assistant's support hours and write a topic. The appointment shows the device and the time of the reservation, also on the assistant's *Today's appointments*. |
| F3 | [US-16](https://github.com/bookademic-team/Bookademic/issues/20) Maintenance | Research Assistant | `/resources/manage` | **Start maintenance** on a device with a reason (at least 5 characters). Its future pending and approved reservations are cancelled and their owners are notified; the device cannot be reserved or handed over. **End maintenance** makes it `AVAILABLE` again. |
| F4 | [US-23](https://github.com/bookademic-team/Bookademic/issues/48) E-mail | Every user | http://localhost:8025 | Every in-app notification of US-04 is also sent as an e-mail; open Mailpit to see them. If Mailpit is stopped, the operation and the in-app notification still work. |
| F5 | [US-05](https://github.com/bookademic-team/Bookademic/issues/9) Usage report | Department Secretary or Admin | `/reports/usage` | Pick a start and an end date and **Show report**: utilisation (within Monday–Friday 08:00–18:00), reservations and cancellations per resource; slots, booked and cancelled appointments per office hour. Other roles get the 403 page. |
| F6 | [US-03](https://github.com/bookademic-team/Bookademic/issues/7) Assign roles | Admin | `/admin/users` | Find a registered user and give them a staff role. After their next login the menu shows the screens of that role. An admin cannot change their own role. |
| + | Theme | Every user | top bar | Switch between light and dark mode with the moon/sun button. |

**Demo tips:** put the training hour a few minutes after the current time, because a training can be recorded only after it has started (US-14). Use weekday dates, because the usage report counts only the lab opening hours. Login is limited to 5 attempts per minute per IP address (ADR-0006); after that the API answers 429.

**Known gap in `v1.0.0`:** some lists show "Student 00000000" or "Host 00000000" instead of the name (*Lab approvals*, *Trainings*, *Today's appointments*, home page, day cancellation), because the backend does not fill `studentName`/`hostName` yet. Found in the demo rehearsal; planned after `v1.0.0`.

## Tests, CI and coverage

```bash
cd backend
dotnet test                                                      # all test projects; the integration tests need Docker (Testcontainers)
dotnet test tests/Bookademic.Tests/Bookademic.Tests.csproj       # unit tests only, no Docker needed
cd ../web
npm ci && npm run lint && npm run build                          # web checks
npm run e2e                                                      # E2E tests against a running docker compose, see web/README.md
```

| Test project | What it checks |
|---|---|
| `backend/tests/Bookademic.Tests` | Unit tests of the rules of each story (main coverage source) |
| `backend/tests/Bookademic.IntegrationTests` | API endpoints against a real PostgreSQL 17 container (Testcontainers), incl. concurrent reservations |
| `backend/tests/Bookademic.ArchitectureTests` | Module boundary rules (ArchUnitNET) |
| `web/e2e` | User journeys in the browser against the whole system (Playwright), see the [E2E scenarios](docs/test/e2e-scenarios.md) |

**Continuous integration (EN-04).** The [CI workflow](.github/workflows/ci.yml) runs on every pull request and push to `develop` and `main`:

- **Backend:** restore, build (warnings are errors), code style check (`dotnet format`), unit, integration and architecture tests, merged coverage report, and a **line-coverage gate of 50 %** (unit and integration tests; the API host and the `*.Contracts` projects are excluded, see [`.github/coverlet.runsettings`](.github/coverlet.runsettings)). The check fails when coverage is below 50 %.
- **Web:** `npm ci`, lint and build.
- **E2E:** Playwright tests against `docker compose up --build`; the HTML report is the artifact `playwright-report`.

| Where | Link |
|---|---|
| CI runs on `develop` | [Actions → CI, branch `develop`](https://github.com/bookademic-team/Bookademic/actions/workflows/ci.yml?query=branch%3Adevelop) |
| Coverage summary | In the run, on the **Summary** page of the "Backend (build, test, coverage)" job: "Coverage gate: unit + integration tests" (the 50 % gate) and "Unit tests only (informational)" (the unit-test-only line coverage asked for in the assignment) |
| Full coverage report | In the run, artifact **`backend-test-results`** → `coverage/index.html` (HTML report) and `TestResults/**/*.trx` (test results); kept for 90 days |

To create the same HTML report locally (from `backend/`):

```bash
dotnet test --collect:"XPlat Code Coverage" --settings ../.github/coverlet.runsettings --results-directory ./TestResults/coverage
dotnet tool install --global dotnet-reportgenerator-globaltool
reportgenerator -reports:"TestResults/coverage/**/coverage.cobertura.xml" -targetdir:coverage -reporttypes:HtmlInline
```

The test strategy, levels and quality gates are described in the [Test Plan](docs/test-plan.md).

## Documentation

| Document | Description | Owner |
|---|---|---|
| [Project Proposal](docs/sprint1/proposal.md) | Problem, evidence, stakeholders, solution, feasibility, risks, license | Melih |
| [System Vision & Boundary](docs/sprint1/vision.md) | Scope, context diagram, constraints, actors and use cases | Melih |
| [Product Backlog](docs/sprint1/backlog.md) | Epics, user stories, acceptance criteria, estimates, owners | Melih |
| [Student Survey](docs/sprint1/survey.md) | Primary-evidence survey and analysis plan | Melih |
| [OpenAPI Contract](docs/api/openapi.yaml) | API-first contract (v0.2.7: `cancelled` in `Slot`; v0.2.6: `429` for `POST /auth/login`, ADR-0006; v0.2.5: `GET /admin/users`, US-03) | Mürsel |
| [Story ↔ API Mapping](docs/api/story-mapping.md) | Traceability from backlog stories to API operations | Mürsel |
| [ADR-0001 Tech Stack](docs/adr/0001-tech-stack.md) | Architecture and technology decisions | Mürsel |
| [Test Plan](docs/test-plan.md) | Test strategy, levels, coverage goals, quality gates | Mirac |
| [Screen List & Flow](docs/ui-screens.md) | Screens per role, main user journey, error messages | Emir |
| [Team Roles & RACI](docs/sprint1/raci.md) | Responsibilities and RACI matrix | Sıla |
| [Git-Flow & Repository Workflow](docs/sprint1/git-flow.md) | Branch model, protection, PR and review rules, releases | Sıla |
| [Individual Contributions](CONTRIBUTIONS.md) | Each member's role, work and GitHub links | Sıla |
| [Meeting Notes](docs/meetings/) | Team decisions and action items | Sıla |

### Sprint 2 – Requirements & Architecture

| Document | Description | Owner |
|---|---|---|
| [Software Requirements Specification](docs/sprint2/srs.md) | Functional requirements (FR), use cases UC-1 … UC-8, data and interface requirements, traceability matrix | Melih |
| [Refined Product Backlog](docs/sprint2/backlog.md) | Sprint 3 MVP selection, refined acceptance criteria, implementation order | Melih |
| [Non-Functional Requirements](docs/sprint2/nfr.md) | Quality requirements (performance, security, reliability, usability, maintainability, portability, privacy) with metrics and targets | Mirac |
| [C4 Model](docs/architecture/c4.md) | Context, container and component diagrams | Mürsel |
| [Deployment View](docs/architecture/deployment.md) | C4 deployment diagram, Docker Compose services and environment variables | Mehmet |
| [UML Diagrams](docs/architecture/uml.md) | Use case, domain class and reservation state machine diagrams | Mürsel |
| [Database Schema](docs/architecture/database.md) | ERD, tables, constraints (`EXCLUDE USING gist`) and module ownership | Mürsel |
| [Sequence Diagrams](docs/architecture/sequence/) | One sequence diagram per owned story (US-02, US-06, US-09, US-13, US-18, US-20) | All members |
| [ADR-0002 JWT Authentication](docs/adr/0002-authentication-with-jwt.md) | Token format, roles and policies, token storage in the Web App | Mürsel |
| [ADR-0003 Notification Events](docs/adr/0003-notification-events-and-appointment-completion.md) | In-process events for notifications and e-mail; appointment completion | Mürsel |
| [UI Prototypes (Figma)](docs/sprint2/ui-prototypes.md) | Figma link, screen-to-frame map, clickable MVP journey, user flows per role; PNG exports in [`figma/`](docs/sprint2/figma/) | Emir |
| [Stand-up Records](docs/meetings/) | Sprint 1 retrospective and Sprint 2 planning (16 November), stand-ups (20 and 22 November) | Sıla |
| [Issue and PR Templates](.github/) | Templates for user stories, tasks, bugs and pull requests | Mehmet |

### Sprint 3 – MVP & CI/CD

| Document | Description | Owner |
|---|---|---|
| [Backend README](backend/README.md) | Backend structure, module and path owners, coding rules, SQL files and seed data | Mürsel |
| [Web README](web/README.md) | Running the web app, configuration, screens and owners | Emir |
| [CI Workflow](.github/workflows/ci.yml) | GitHub Actions build, tests and 50 % coverage gate (EN-04) | Mehmet |
| [ADR-0004 Shared Transaction](docs/adr/0004-shared-transaction-across-modules.md) | One transaction across module DbContexts (unit of work), events after commit, advisory locks | Mürsel |
| [ADR-0005 No-Show Lab Reservations](docs/adr/0005-no-show-lab-reservations.md) | Superseded by ADR-0008 (no-show recorded as `COMPLETED` with a history reason) | Mürsel |
| [ADR-0006 Login Throttling](docs/adr/0006-login-rate-limiting.md) | 5 login attempts per minute per IP, then 429 | Mürsel |
| [ADR-0007 SQL Schema Files](docs/adr/0007-hand-written-sql-schema-files.md) | Hand-written PostgreSQL files with checksums instead of EF Core migrations | Mürsel |
| [ADR-0008 No-Show Status](docs/adr/0008-no-show-status.md) | Separate final status `NO_SHOW` for approved lab reservations that are never picked up (replaces ADR-0005) | Mürsel |
| [Sprint 3 Test Report](docs/test-plan.md#7-sprint-3-test-report) | Test runs, coverage per module (unit + integration and unit only), results per story, concurrency test, NFR checks | Mirac |
| [Stand-up Records and Retrospective](docs/meetings/) | Sprint 3 kick-off (7 December), stand-ups (8–13 December), demo rehearsal (13 December), Sprint 3 retrospective with action items for the Final sprint | Sıla |

### Final – Quality and release

| Document | Description | Owner |
|---|---|---|
| [SonarQube Workflow](.github/workflows/sonar.yml) | SonarQube Cloud analysis of backend and web on every push to `develop` and every pull request into `develop` | Mehmet |
| [Technical-Debt Report](docs/quality/technical-debt.md) | SonarQube results, NFR-MAIN-04 and NFR-SEC-07 check, findings with decisions, technical-debt plan | Mehmet |
| [E2E Acceptance Scenarios](docs/test/e2e-scenarios.md) | Given/When/Then scenarios for the demo journey and every Final story, test data and shared setup | Melih |
| [E2E Tests (Playwright)](web/e2e/) | Playwright tests against `docker compose up --build`, run in CI as the *E2E (Playwright)* job | Mirac |
| [Final Test Report](docs/test-plan.md) | Unit, integration and E2E results of the Final sprint, coverage per module, open findings ([#181](https://github.com/bookademic-team/Bookademic/pull/181)) | Mirac |
| [Sequence Diagrams US-05, US-23](docs/architecture/sequence/) | Usage report across the module contracts; e-mail queue with retries | Sıla |
| [Final Records](docs/meetings/) | Final planning (18 December), stand-ups (21–24 December), demo rehearsal (24 December), Final retrospective (26 December) | Sıla |
| [Git-Flow merge rule](docs/sprint1/git-flow.md#3-from-issue-to-merge) | Who merges, update before merge, merge order, branches kept (Sprint 3 action R5) | Sıla |

## Repository structure

```text
.
├── backend/              # .NET 10 solution: API host, modules M1–M4, tests (see backend/README.md)
├── web/                  # Vite + React + Ant Design web app (see web/README.md)
├── docs/
│   ├── adr/              # architecture decision records
│   ├── api/              # openapi.yaml and story mapping
│   ├── architecture/     # C4, deployment, UML, database schema, sequence diagrams
│   ├── meetings/         # meeting notes and stand-up records
│   ├── quality/          # technical-debt report
│   ├── sprint1/          # proposal, vision, backlog, survey, RACI, Git-Flow
│   ├── sprint2/          # SRS, refined backlog, non-functional requirements
│   ├── test/             # E2E scenarios
│   ├── test-plan.md
│   └── ui-screens.md
├── .github/              # CI workflow, coverage settings, issue and pull request templates
├── .env.example          # default settings for docker compose (database, JWT key, login limit)
├── CONTRIBUTIONS.md      # individual contributions with GitHub links
├── docker-compose.yml
├── LICENSE
└── README.md
```

## Team

| Member | Role |
|---|---|
| Melih | Product Owner & Requirements Engineer |
| Sıla | Scrum Master & Agile Process Coach |
| Mürsel | Lead Software Architect & Technical Lead |
| Mirac | Quality Assurance & Test Automation Engineer |
| Mehmet | DevOps & CI/CD Infrastructure Engineer |
| Emir | Implementation & Integration Engineer |

Detailed responsibilities are in the [RACI matrix](docs/sprint1/raci.md); each member's Issues, pull requests, reviews and commits are listed in [CONTRIBUTIONS.md](CONTRIBUTIONS.md).

## How we work

Full rules: [Git-Flow & Repository Workflow](docs/sprint1/git-flow.md).

- **Branches (Git-Flow):** `main` holds released versions only; `develop` is the integration branch; every task gets its own `feature/<issue-no>-<short-name>` branch created from `develop`.
- **Issues:** every user story, enabler and fix is a GitHub Issue with module, priority and story-point labels, tracked on the GitHub Projects board.
- **Pull requests:** every change reaches `develop` through a PR that references its Issue (`Closes #<no>`) and has at least one approving review. Nobody approves their own PR.
- **Merging:** "Create a merge commit" only (no squash), and branches are kept, so each member's commit history stays intact.
- **Commit messages:** [Conventional Commits](https://www.conventionalcommits.org/) in English, e.g. `feat(M2): add overlap check for reservations (#12)`.
- **Releases:** at the end of each sprint `develop` is merged into `main` and tagged (`v0.1.0-sprint1`, …).

## Roadmap

| Sprint | Deliverables |
|---|---|
| Sprint 1 | Proposal, vision and boundary, OpenAPI draft, roles and RACI, Git-Flow, initial backlog |
| Sprint 2 | SRS and refined backlog, non-functional requirements, Figma prototypes, C4 and UML |
| Sprint 3 | First working MVP, GitHub Actions CI with ≥ 50% unit-test coverage |
| Final | Live product with one Docker command, integration and E2E test report, SonarQube report, demo and architectural defense |

## License

Released under the [MIT License](LICENSE).
