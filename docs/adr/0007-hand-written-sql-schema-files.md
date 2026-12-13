# ADR 0007 – Hand-Written SQL Files Instead of EF Core Migrations

| Field | Value |
|---|---|
| Status | Proposed (13 Dec 2026, in review in the #104 pull request; implemented in Sprint 3: backend skeleton #109; every module's tables since) |
| Date | 2026-12-13 |
| Decision owner (A) | Mürsel – Lead Software Architect |
| Consulted (C) | Mirac (review of #109: checksums, seed rule, numbering), Mehmet (DevOps, compose), all story owners |
| Informed (I) | Melih (PO), Sıla (SM) |
| Supersedes | The "code-first migrations" part of the *Data access* row in [ADR-0001](0001-tech-stack.md); EF Core 10 + Npgsql stay for mapping and queries |
| Related work | [Database](../architecture/database.md), [backend README – Database](../../backend/README.md#database-plain-postgresql-files), `SqlScriptRunner`, issue #104 |

## Context

ADR-0001 chose EF Core with code-first migrations: the schema is generated from C# classes and versioned as migration files. When Sprint 3 started, two problems became clear:

1. **The schema relies on PostgreSQL features that EF Core migrations do not express well.** The core rule of the project is an `EXCLUDE USING gist (resource_id WITH =, period WITH &&) WHERE (status IN (...))` constraint on `booking.reservations` (`btree_gist` extension, `tstzrange`). Partial and expression indexes (`lower(email)`), `CHECK` constraints and four schemas would all have to be written as raw SQL inside migrations anyway.
2. **The team must be able to read and explain the schema.** Most members were new to EF Core. Generated migration code (model snapshots, `migrationBuilder` calls) is hard to review and to present to the instructor, while plain SQL is what the team already wrote and tried in pgAdmin.

## Decision

**Each module's tables are written by hand in numbered PostgreSQL files, applied once at API start-up and recorded in a version table. EF Core is used only to map classes to these tables and to run LINQ queries.**

1. **Files.** `src/Modules/<Module>/.../Persistence/Sql/NNN_lowercase_name.sql` (pattern `^\d{3}_[a-z0-9_]+\.sql$`), embedded in the module assembly. Numbers are reserved per module in the backend README, so two people never pick the same one. Every module owns exactly one schema (ADR-0001) and its files touch only that schema.
2. **Runner.** At start-up `SqlScriptRunner` takes a PostgreSQL advisory lock (so two API instances never run files at the same time), runs every file that is not yet in `public.schema_versions` in its own transaction, in module and number order, and records `(module, script, checksum)`.
3. **Merged files are never edited.** The SHA-256 checksum (line endings normalised to LF, so Windows and Linux agree) is stored; if a merged file changes, the API **refuses to start** with a clear message instead of silently skipping it. A change is a new file (`003_add_…sql` with `ALTER TABLE`).
4. **Seed data separately.** Synthetic demo data lives in `Persistence/Seed/` and runs only when `Database:ApplySeedData = true` (Development and Docker Compose), never in the tests (KVKK: invented names, `demo.` e-mail addresses).
5. **EF Core maps, it does not create.** Each `ModuleDbContext` maps classes to the existing tables (snake_case names by convention); there are no migrations and no `EnsureCreated`. The four steps of a story are: SQL file → C# class and mapping → service (rules and LINQ) → controller.
6. **Checked automatically.** `SqlScriptNamesTests` (name pattern, no duplicate numbers), `SqlScriptRunnerTests` (all schemas created, checksum recorded, a changed file stops start-up) and every integration test, which starts from an empty PostgreSQL 17 container and runs all files.

## Consequences

**Positive**

- The schema is exactly what the review sees: constraints, indexes and comments in one readable SQL file per change.
- PostgreSQL features (`EXCLUDE`, `btree_gist`, partial and expression indexes, `CHECK`) are used directly.
- A fresh database (`docker compose down -v`) and an existing one reach the same state; the integration tests prove it on every CI run.
- Accidental edits of applied files are caught at start-up, not in production data.

**Negative and accepted**

- Mapping and SQL can drift apart (a column renamed in SQL but not in C#). The integration tests catch this because every endpoint runs against the real schema.
- No automatic "down" scripts. A mistake is fixed with a new forward file; with synthetic data, a developer can also reset the local database.
- Developers write some SQL by hand. This was a goal, not a cost, for this team.

## Alternatives considered

**EF Core code-first migrations (ADR-0001).** Replaced, for the reasons in Context.

**DbUp, Flyway or Liquibase.** Rejected. They solve the same problem, but add a dependency (or a JVM container for Flyway/Liquibase) for about 150 lines of runner code that the team understands fully.

**`EnsureCreated()` from the EF model.** Rejected. It cannot evolve an existing database and cannot express the `EXCLUDE` constraint.
