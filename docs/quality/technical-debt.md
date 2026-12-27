# SonarQube Static Analysis and Technical-Debt Report

| Field | Value |
| --- | --- |
| Tool | SonarQube Cloud (sonarcloud.io), quality profile "Sonar way", quality gate "Sonar way" |
| Projects | `bookademic-team_Bookademic` (backend, .NET 10) and `bookademic-team_Bookademic-web` (web, React) |
| Workflow | [.github/workflows/sonar.yml](../../.github/workflows/sonar.yml), runs on every push to `develop` and on pull requests into `develop` (SonarQube Cloud Free plan: main branch and pull requests) |
| Analysed commit | SonarQube Cloud: `c286073` (`develop` @ `ba52f86` + this workflow and report). Local pre-analysis: `develop` @ `7bd4f53` |
| Dashboards | Backend: https://sonarcloud.io/project/overview?id=bookademic-team_Bookademic · Web: https://sonarcloud.io/project/overview?id=bookademic-team_Bookademic-web |
| Owner | Mehmet (DevOps), see [RACI](../sprint1/raci.md) |

> **Status (23 December):** numbers from the first SonarQube Cloud analysis of `develop` (commit `c286073`, branch `feature/140-sonarqube` analysed once as the main branch, because SonarQube Cloud analyses pull requests only after the main branch). The quality gate passes for both projects, on `develop` and on pull request #159. All numbers are refreshed from the run on the final release commit before the submission.

## 1. Summary

| Measure | Backend | Web |
| --- | --- | --- |
| Lines of code | 3.5k | 2.5k (local pre-analysis) |
| Quality gate ("Sonar way") | Passed (`develop` and pull request #159) | Passed (`develop` and pull request #159) |
| Open issues | 17 | 9 |
| Security issues (rating) | 3 (E): 2 Blocker (B15–B16), 1 Low (B1) | 0 (A) |
| Security hotspots (review rating) | 0 (A) | 0 (A) |
| Reliability issues (rating) | 1 (A): 1 Medium (B2) | 9 (D): 1 High (W1), 8 Medium (W2–W9) |
| Maintainability issues (rating) | 13 (A) | 0 (A) |
| Technical debt | 5 min (all in `Program.cs`) | 0 |
| Debt ratio | 0.0 % | 0.0 % |
| Duplicated lines | 0.0 % | 1.0 % |
| Coverage | 98.9 % (unit + integration tests; CI gate: 98.53 % line coverage, see note) | Not measured (see note) |
| Analysis warnings | 1, PL/SQL (see note); fixed by excluding `.sql` files | 0 |

**Security rating E** comes only from B15–B16. After they are marked *Accepted* (reason in 3.1) and B1 is fixed, the expected rating is A.

**Reliability rating D (web)** comes from W1–W9: one `sort()` without a compare function and eight promises without error handling. The fixes are small (section 4); the expected rating after them is A.

**Backend coverage: SonarQube 98.9 %, CI 98.53 %.** Both come from the same unit and integration tests with the same scope (the API host and the `*.Contracts` projects are excluded: `sonar.coverage.exclusions` in the workflow, `.github/coverlet.runsettings` in CI). The CI gate reports *line* coverage (CI run on commit `cdabf96`). SonarQube's *Coverage* combines line and condition (branch) coverage, so the two numbers differ slightly; neither is close to the 50 % limit.

**Web coverage is not measured.** The web app has no unit tests; it is tested end to end with Playwright against the running system (#139, `web/e2e`), and end-to-end tests do not produce line coverage. The workflow therefore excludes all web files from coverage (`sonar.coverage.exclusions=**/*`), so the "coverage on new code" condition of the quality gate does not apply to `web/` and cannot fail pull requests that change only the web app. The course requirement (at least 50 % unit-test coverage) is met by the backend, where the business rules are.

**PL/SQL analysis warning (backend).** SonarQube Cloud read the module SQL files (`Persistence/Sql`, `Persistence/Seed`) with its PL/SQL (Oracle) analyzer and warned that four of its rules need an Oracle data dictionary. Our SQL is PostgreSQL 17 DDL and seed data, so Oracle rules do not apply. The workflow therefore excludes `**/*.sql` from the analysis (`sonar.exclusions`); the SQL is covered by the integration tests, which apply every file to a real PostgreSQL 17 database.

A local pre-analysis with SonarQube Community 26.12 on `develop` @ `7bd4f53` (14 December) found the same backend findings except B15–B16 and the same 9 web findings.

## 2. NFR check

| NFR | Target | Backend | Web | Met? |
| --- | --- | --- | --- | --- |
| [NFR-MAIN-04](../sprint2/nfr.md) code quality | Maintainability rating A, duplication < 3 %, debt ratio < 5 % | A, 0.0 %, 0.0 % | A, 1.0 %, 0.0 % | Yes |
| [NFR-SEC-07](../sprint2/nfr.md) no known vulnerabilities | 0 Blocker/Critical vulnerabilities, 0 unreviewed hotspots, 0 committed secrets | 0 open Blocker/Critical after B15–B16 were marked *Accepted*; 0 hotspots | 0 vulnerabilities, 0 hotspots | Yes, **only with the acceptance of B15–B16** (reason in 3.1). Without it the backend has 2 Blocker vulnerabilities and the requirement is not met. The only committed key is the development placeholder. |

## 3. Findings

### 3.1 Backend

| # | Severity | Rule | Where | Finding | Decision |
| --- | --- | --- | --- | --- | --- |
| B1 | Minor (vulnerability) | docker:S6471 | `backend/Dockerfile:9` | The API container runs as `root`. | **Fix:** add `USER $APP_UID` (non-root user of the `aspnet` image). |
| B15 | Blocker (vulnerability) | csharpsquid:S6781 | `AuthSetup.cs:33` (token validation) | "JWT secret keys should not be disclosed": the key is read from `Jwt:SigningKey`, and a value for it is committed in `appsettings.Development.json` (and as the default in `docker-compose.yml` / `.env.example`). | **Accept:** the committed value is the documented development key `dev-only-signing-key-change-me-…`, used only for the local one-command run (`docker compose up`) and never for a real deployment. Any shared or public deployment sets its own random key through `JWT_SIGNING_KEY` / `Jwt__SigningKey` (README, `.env.example`, deployment view). No production key is in the repository. |
| B16 | Blocker (vulnerability) | csharpsquid:S6781 | `JwtTokenIssuer.cs:31` (token issuing, US-02) | Same finding at the place where the same key signs tokens. | **Accept**, same reason as B15. |
| B2 | Reliability, Medium | csharpsquid:S6966 | `Program.cs:55` | `app.Run()` instead of `await app.RunAsync()`. | **Fix.** |
| B3 | Info | ASP0027 | `Program.cs:58` | `public partial class Program { }` is no longer needed in .NET 10. | **Fix:** remove it (tests use `WebApplicationFactory<Program>`, still works). |
| B4–B6 | Major | CS8602, CS8604 | `IncomingAppointmentsEndpointTests.cs:94,150,167` | Possible null reference in test code. | **Fix** together with #114 (warnings as errors). |
| B7–B9 | Info | CA1859 | `DayCancellationService`, `AppointmentService`, `OfficeHourService` (`Lock…Async`) | Return type could be `Task<int>`. | **Accept:** these helpers only take a PostgreSQL advisory lock; the row count they would return has no meaning. |
| B10–B11 | Info | CA1862 | `ResourceSearchService.cs:50`, `OfficeHourService.cs:66` | `ToLower()` comparison instead of `string.Equals(…, OrdinalIgnoreCase)`. | **Accept:** both are EF Core queries; `ToLower()` becomes SQL `lower()`, while `string.Equals(…, StringComparison)` cannot be translated. |
| B12–B13 | Info | CA1873 | `ReservationStatusChangedHandler.cs:38`, `SqlScriptRunner.cs:130` | Log argument evaluated even when logging is off. | **Accept** (low cost, not on a hot path). |
| B14 | Info | SYSLIB1045 | `DemoUsersSeedTests.cs:29` | Use `[GeneratedRegex]`. | **Accept** (test code). |

### 3.2 Web

| # | Severity | Rule | Where | Finding | Decision |
| --- | --- | --- | --- | --- | --- |
| W1 | Critical (bug) | javascript:S2871 | `LabApprovalsPage.jsx:22` | `sort()` without a compare function sorts numbers as text. | **Fix:** pass a compare function. |
| W2–W9 | Major (bug) | javascript:S9383 | `NotificationBell.jsx:25`, `LabApprovalsPage.jsx:71,107,112,133`, `LabReservePage.jsx:54`, `TrainingsPage.jsx:102,114` | A promise is neither awaited nor given a `.catch`, so an API error is lost silently. | **Fix:** `await` inside `try/catch` or add `.catch(showError)`. |

## 4. Technical-debt plan

| Item | Findings | Owner | Target |
| --- | --- | --- | --- |
| Floating promises and sort in the web pages | W1–W9 | Page owners (Melih, Mürsel, Mehmet) | Final code freeze |
| Non-root API container, `RunAsync`, `Program` stub | B1–B3 | Mehmet | Final code freeze |
| Nullable warnings in tests, warnings as errors | B4–B6 | Mehmet (#114) | Final code freeze |
| Accepted findings | B7–B16 | – | Marked "Accepted" in SonarQube Cloud with the reason above |

## 5. How to reproduce

1. Push to `develop`, open a pull request into `develop`, or run **Actions → SonarQube → Run workflow** on `develop`.
2. The backend job builds the solution between `dotnet sonarscanner begin` and `end`, runs the unit and integration tests with OpenCover coverage, and uploads the result. The web job scans `web/src`.
3. Results appear on the dashboards above; the pull request decoration shows new issues on each pull request.
