# Bookademic – Backend

ASP.NET Core 10 modular monolith (ADR-0001). One API process with four modules: M1 Identity, M2 Booking Core, M3 Lab and M4 Office Hours. Each module owns one PostgreSQL schema. This README covers the Sprint 3 skeleton: how to run it, the rules for adding code, and **who owns which part**.

| Field | Value |
|---|---|
| Owner of the skeleton | Mürsel (Lead Software Architect) |
| Sprint | Sprint 3 – MVP & CI/CD, release `v0.3.0-sprint3` |
| Contract | [`docs/api/openapi.yaml`](../docs/api/openapi.yaml) v0.2.3, base path `/api/v1` |
| Architecture | [C4](../docs/architecture/c4.md), [UML](../docs/architecture/uml.md), [ERD](../docs/architecture/database.md), [ADR-0001](../docs/adr/0001-tech-stack.md), [ADR-0002](../docs/adr/0002-authentication-with-jwt.md), [ADR-0003](../docs/adr/0003-notification-events-and-appointment-completion.md) |

## Run it

```bash
docker compose up --build            # from the repository root: db, api, web, mailpit
curl http://localhost:8080/health    # → Healthy
```

For development without Docker for the API, start only the database with `docker compose up -d db`, then run `dotnet run --project src/Bookademic.Api` in `backend/`. In Development, `appsettings.Development.json` supplies a local connection string and a development signing key.

```bash
dotnet build                 # whole solution
dotnet test                  # all three test projects; the integration tests need Docker
```

## Structure

```text
backend/
├── Bookademic.sln
├── Directory.Build.props        # net10.0, nullable, implicit usings for every project
├── Directory.Packages.props     # ALL NuGet versions (central package management)
├── Dockerfile                   # sdk:10.0 → aspnet:10.0
├── src/
│   ├── Bookademic.Api/          # host only: Program.cs + Infrastructure/ (auth, problem details, health)
│   ├── Bookademic.SharedKernel/ # events, errors, roles, unit of work, SQL file runner, Istanbul time
│   └── Modules/
│       ├── Identity/Bookademic.Identity/                         # M1, schema identity   (Persistence/Sql/*.sql)
│       ├── Booking/Bookademic.Booking.Contracts + .Core/         # M2, schema booking
│       ├── Lab/Bookademic.Lab.Contracts + Bookademic.Lab/        # M3, schema lab
│       └── OfficeHours/Bookademic.OfficeHours.Contracts + Bookademic.OfficeHours/  # M4, schema office_hours
└── tests/
    ├── Bookademic.Tests/              # unit tests (main coverage source)
    ├── Bookademic.IntegrationTests/   # Testcontainers PostgreSQL 17 + in-memory API
    └── Bookademic.ArchitectureTests/  # module boundary rules (ArchUnitNET + references)
```

## What the skeleton contains, and what it does not

The skeleton contains only the shared foundation. **No story is implemented in it**, so every story is written, committed and reviewed by its owner from their own GitHub account.

| In the skeleton (Mürsel) | Not in the skeleton (belongs to a story) |
|---|---|
| Solution, projects, references, central package versions, Dockerfile, compose `api` service | GitHub Actions workflow and coverage gate → **EN-04 Mehmet** |
| JWT **validation** (ADR-0002), fallback policy, named policies, 401/403 as problem+json | Register, login, JWT **issuing**, `/users/me`, seed users → **US-01/US-02 Mehmet** |
| Problem details with `code`; `DomainException`; SQLSTATE 23P01 → 409 `SLOT_UNAVAILABLE` | Entities and tables of `identity`, `lab`, `office_hours` → story owners (below) |
| `IEventPublisher` with delivery after commit (ADR-0003), `IUnitOfWork` with one shared transaction | Notification handlers → **US-04 Mehmet** |
| `booking.reservations` + `status_changes` tables and the `EXCLUDE USING gist` constraint (`001_create_booking_tables.sql`) | Reservation rules and state transitions → **US-06/US-08 Mürsel, US-09 Sıla** |
| Contracts: `IBookingEngine`, `IEligibilityPolicy`, `IAppointmentLookup`, the ADR-0003 events | Implementations of `IEligibilityPolicy` and `IAppointmentLookup` → US-06 Mürsel, US-18 Emir |
| Read methods of `IBookingEngine` (`GetAsync`, `HasActiveReservationAsync`, `CountApprovedAsync`, `FindBusyResourcesAsync`) | Every endpoint of the OpenAPI contract |
| `/health`, CORS for `http://localhost:5173`, JSON enums as strings, SQL files applied at startup | Frontend → **Emir** (frontend skeleton) |

## Who owns what

Edit only the paths you own. If your story needs a change in a path you do not own, open the PR anyway and request a review from the path owner. Do not work around the change.

| Path | Owner | Others |
|---|---|---|
| `src/Bookademic.Api/**` (`Program.cs`, `Infrastructure/`) | Mürsel | Do not edit. Modules are already registered; nothing needs to be added here. |
| `src/Bookademic.SharedKernel/**` | Mürsel | Changes only through a PR reviewed by Mürsel. |
| `Directory.*.props`, `Bookademic.sln`, `Dockerfile` | Mürsel | A new package may be added to `Directory.Packages.props` in your PR; Mürsel reviews it. |
| `src/Modules/Booking/Bookademic.Booking.Contracts/**` | Mürsel | **Signatures change only with Mürsel's approval**: they break other people's code. |
| `src/Modules/Booking/Bookademic.Booking.Core/**` | Mürsel (US-06, US-08) | **Sıla (US-09)**: `Engine/BookingEngine.Cancel.cs`, `Controllers/ReservationsController.Cancel.cs` and their tests. |
| `src/Modules/Identity/**` | **Mehmet** (US-01, US-02, US-04) | – |
| `src/Modules/Lab/Bookademic.Lab/**` | **Melih** (US-11 `Resource`, US-13, US-14) | **Sıla (US-12)**: `Controllers/ResourcesController.Search.cs` (`GET /resources` list and filters) and its service. **Mürsel (US-06)**: `Eligibility/LabEligibilityPolicy.cs` and the `lab_approvals` / `training_authorizations` entities, which Melih then uses in US-13/US-14. |
| `src/Modules/Lab/Bookademic.Lab.Contracts/**` | Melih | – |
| `src/Modules/OfficeHours/Bookademic.OfficeHours/**` | **Emir** (US-17, US-18, US-19, daily-limit policy, `AppointmentLookup`) | **Mirac (US-20)**: `Controllers/OfficeHoursController.Cancellations.cs` (`POST /office-hours/{id}/cancellations`), its service and the `OfficeHourDayCancelled` publication. |
| `src/Modules/OfficeHours/Bookademic.OfficeHours.Contracts/**` | Emir | – |
| `tests/Bookademic.Tests/<Module>/**` | Each story owner, for their own story | **Mirac (US-07)**: `Booking/` conflict-engine tests. |
| `tests/Bookademic.IntegrationTests/**` | Mürsel (`ApiFactory`) | **Mirac (US-07)**: concurrency test in `Booking/`. Everyone may add tests for their own endpoints. |
| `tests/Bookademic.ArchitectureTests/**` | Mürsel | Do not weaken a rule to make your PR pass. Fix the reference instead. |
| SQL files: `<Module>/Persistence/Sql/` | Owner of that module's tables | Only the module owner adds files (see below). |

## Rules (checked in review and partly in CI)

1. **Module boundaries.** A module references only the `*.Contracts` project of another module, never its internal project, and reads and writes only its own schema. `ArchitectureTests` fail otherwise.
2. **One booking engine.** Lab reservations and appointments are created, and their status changed, only through `IBookingEngine`. M3 and M4 never touch `booking.*`. For an appointment, `ResourceId` is the slot id.
3. **Errors.** Throw `DomainException` with a code from `ErrorCodes`, e.g. `throw DomainException.Conflict(ErrorCodes.ScheduleOverlap)`. Do not build error responses yourself. The host turns the exception into problem+json with `code`.
4. **Authorization.** Every endpoint requires a token by default (fallback policy). Use `[Authorize(Policy = Policies.LabManagers)]` or `[Authorize(Roles = Roles.Student)]` on the action. Only `register` and `login` use `[AllowAnonymous]`. Check ownership in the endpoint (403 `FORBIDDEN`). The caller's id is `User.GetUserId()`. Where two people share a controller (`ReservationsController.Cancel.cs`, `ResourcesController.Search.cs`, `OfficeHoursController.Cancellations.cs`), the second person takes their service as an action parameter: `[FromServices] ResourceSearchService search`.
5. **Transactions across modules.** When M4 writes its own row and creates or cancels a reservation in M2 (US-18, US-20), wrap both in `IUnitOfWork.ExecuteAsync`. Events published inside are delivered only after commit.
6. **Events.** Publish with `IEventPublisher.PublishAsync(new X(...))`. Subscribe by registering `IEventHandler<X>` in your module's `Add…Module()`. A failing handler never fails the request.
7. **Time.** Inject `TimeProvider` and never use `DateTime.Now`. Use `Istanbul.DateOf(...)` and `Istanbul.Today(clock)` for "same day" and "today or later" rules. Store UTC.
8. **Data.** Use synthetic data only, in seeds and tests (KVKK). Never commit a real `.env` or a real key.
9. **Endpoints.** Add your actions to the controller named in your story's comment (`Controllers/`), using the path, body, status codes and error codes of OpenAPI v0.2.3. If the contract must change, change `openapi.yaml` in the same PR.

## Writing a story: SQL → class → service → controller

Every story follows the same four steps.

1. **SQL** – the table, in `Persistence/Sql/00N_….sql` (see the next section).
2. **Class** – a C# entity in `Domain/` (or `Entities/`), mapped in the module DbContext's `ConfigureModel`.
3. **Service** – `Services/XService.cs`: the rules of the acceptance criteria and the LINQ queries. Rule violations are `throw DomainException…`. Register it in the module's `Add…Module()`: `services.AddScoped<ResourceService>();`.
4. **Controller** – `Controllers/XController.cs`: one short action per OpenAPI operation that calls the service.

```csharp
// Services/ResourceService.cs
public class ResourceService(LabDbContext db)
{
    public async Task<ResourceDto> CreateAsync(CreateResourceRequest request, CancellationToken ct)
    {
        if (request.SerialNumber is not null &&
            await db.Resources.AnyAsync(r => r.SerialNumber == request.SerialNumber, ct))
            throw DomainException.Conflict(ErrorCodes.DuplicateSerialNumber);   // → 409 problem+json

        var resource = new Resource(Guid.NewGuid(), request.Name, request.Type, request.Category,
                                    request.Location, request.SerialNumber);
        db.Resources.Add(resource);
        await db.SaveChangesAsync(ct);
        return ResourceDto.From(resource);
    }
}

// Controllers/ResourcesController.cs
[HttpPost]
[Authorize(Policy = Policies.LabManagers)]                  // RESEARCH_ASSISTANT or ADMIN, else 403
public async Task<ActionResult<ResourceDto>> Create(CreateResourceRequest request, CancellationToken ct)
{
    var created = await service.CreateAsync(request, ct);
    return Created($"/api/v1/resources/{created.Id}", created);  // 201
}
```

The controller gets the service through its constructor: `public partial class ResourcesController(ResourceService service) : ControllerBase`. The caller's id is `User.GetUserId()`. Where two people share a controller (`ReservationsController.Cancel.cs`, `ResourcesController.Search.cs`, `OfficeHoursController.Cancellations.cs`), the second person takes their service as an action parameter: `[FromServices] ResourceSearchService search`. Missing or invalid fields → `400 VALIDATION_ERROR` automatically with `[ApiController]` and `[Required]` / `[StringLength]` on the request class.

## Database: plain PostgreSQL files

We do **not** use EF Core migrations. Every table is written by hand in PostgreSQL, so anyone can read it and explain it.

- Each module has `Persistence/Sql/`, with files named `000_…sql`, `001_…sql`, `002_…sql`, …
- At API startup (`docker compose up`, `dotnet run`, the integration tests), `SqlScriptRunner` runs the files that have not run yet, in name order, each in one transaction, and records them in `public.schema_versions`.
- EF Core is used only to **map C# classes to these tables** (`ConfigureModel` in the module's DbContext) and to write queries in LINQ. C# names become snake_case automatically (`ResourceId` → `resource_id`), so they match the SQL.

**Adding a table (module owners only):**

1. Create the next file in your module, e.g. `src/Modules/Lab/Bookademic.Lab/Persistence/Sql/001_create_resources.sql`. Write `CREATE TABLE lab.resources (…)` with the columns, `CHECK`s and indexes from `docs/architecture/database.md`. Name constraints the same way as `001_create_booking_tables.sql` (`pk_…`, `ck_…`, `fk_…`, `ix_…`).
2. Add the C# class and map it in your DbContext: `modelBuilder.Entity<Resource>(e => { e.ToTable("resources"); e.HasKey(x => x.Id); });`.
3. Start the API (or run the tests). The file runs once.

**Never edit a file that is already merged.** It has already run on everyone's database and will not run again. To change a table, add a new file such as `002_add_serial_number_to_resources.sql` with `ALTER TABLE …`. If you need a clean database locally: `docker compose down -v`.

To see what is in the database: `docker compose exec db psql -U bookademic -d bookademic`, then `\dt booking.*` or `SELECT * FROM public.schema_versions;`.

## First-time check of the skeleton (Mürsel, once)

The skeleton was written where NuGet was not reachable, so this check runs once on a developer machine before the skeleton PR:

1. `cd backend && dotnet restore`. If a package version in `Directory.Packages.props` is not found, change it to the newest stable 10.0.x (or the newest stable version for test packages).
2. `dotnet build && dotnet test`. All three test projects should be green; the integration tests need Docker running.
3. `docker compose up --build` from the repository root, then `curl http://localhost:8080/health`.
