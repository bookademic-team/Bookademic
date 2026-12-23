# SonarQube Static Analysis and Technical-Debt Report

| Field | Value |
| --- | --- |
| Tool | SonarQube Cloud (sonarcloud.io), quality profile "Sonar way", quality gate "Sonar way" |
| Projects | `bookademic-team_Bookademic` (backend, .NET 10) and `bookademic-team_Bookademic-web` (web, React) |
| Workflow | [.github/workflows/sonar.yml](../../.github/workflows/sonar.yml), runs on every push to `develop` and on pull requests into `develop` (SonarQube Cloud Free plan: main branch and pull requests) |
| Analysed commit | `develop` @ `7bd4f53` (release `v0.3.0-sprint3` + Sprint 3 records) |
| Dashboards | Backend: https://sonarcloud.io/project/overview?id=bookademic-team_Bookademic · Web: https://sonarcloud.io/project/overview?id=bookademic-team_Bookademic-web |
| Owner | Mehmet (DevOps), see [RACI](../sprint1/raci.md) |

> **Note:** the numbers below come from the first analysis. They are replaced with the numbers of the SonarQube Cloud run on the final release commit before the submission.

## 1. Summary

| Measure | Backend | Web |
| --- | --- | --- |
| Lines of code | 3,062 | 2,550 |
| Quality gate | Passed | Passed |
| Bugs (reliability rating) | 0 (A) | 9 (D) |
| Vulnerabilities (security rating) | 1 (B) | 0 (A) |
| Security hotspots | 0 | 0 |
| Code smells (maintainability rating) | 13 (A) | 0 (A) |
| Technical debt (maintainability) | 5 min (debt ratio 0.0 %) | 0 min* |
| Duplicated lines | 0.0 % | 1.1 % |
| Coverage (unit + integration) | 98.9 % (719 tests) | not measured (no web tests yet) |
| Cyclomatic / cognitive complexity | 772 / 295 | – |

\* The 9 web bugs need about 50 min to fix; Sonar counts this as reliability effort, not as maintainability debt.

## 2. Findings

### 2.1 Backend

| # | Severity | Rule | Where | Finding | Decision |
| --- | --- | --- | --- | --- | --- |
| B1 | Minor (vulnerability) | docker:S6471 | `backend/Dockerfile:9` | The API container runs as `root`. | **Fix:** add `USER $APP_UID` (non-root user of the `aspnet` image). |
| B2 | Major | csharpsquid:S6966 | `Program.cs:55` | `app.Run()` instead of `await app.RunAsync()`. | **Fix.** |
| B3 | Info | ASP0027 | `Program.cs:58` | `public partial class Program { }` is no longer needed in .NET 10. | **Fix:** remove it (tests use `WebApplicationFactory<Program>`, still works). |
| B4–B6 | Major | CS8602, CS8604 | `IncomingAppointmentsEndpointTests.cs:94,150,167` | Possible null reference in test code. | **Fix** together with #114 (warnings as errors). |
| B7–B9 | Info | CA1859 | `DayCancellationService`, `AppointmentService`, `OfficeHourService` (`Lock…Async`) | Return type could be `Task<int>`. | **Accept:** these helpers only take a PostgreSQL advisory lock; the row count they would return has no meaning. |
| B10–B11 | Info | CA1862 | `ResourceSearchService.cs:50`, `OfficeHourService.cs:66` | `ToLower()` comparison instead of `string.Equals(…, OrdinalIgnoreCase)`. | **Accept:** both are EF Core queries; `ToLower()` becomes SQL `lower()`, while `string.Equals(…, StringComparison)` cannot be translated. |
| B12–B13 | Info | CA1873 | `ReservationStatusChangedHandler.cs:38`, `SqlScriptRunner.cs:130` | Log argument evaluated even when logging is off. | **Accept** (low cost, not on a hot path). |
| B14 | Info | SYSLIB1045 | `DemoUsersSeedTests.cs:29` | Use `[GeneratedRegex]`. | **Accept** (test code). |

### 2.2 Web

| # | Severity | Rule | Where | Finding | Decision |
| --- | --- | --- | --- | --- | --- |
| W1 | Critical (bug) | javascript:S2871 | `LabApprovalsPage.jsx:22` | `sort()` without a compare function sorts numbers as text. | **Fix:** pass a compare function. |
| W2–W9 | Major (bug) | javascript:S9383 | `NotificationBell.jsx:25`, `LabApprovalsPage.jsx:71,107,112,133`, `LabReservePage.jsx:54`, `TrainingsPage.jsx:102,114` | A promise is neither awaited nor given a `.catch`, so an API error is lost silently. | **Fix:** `await` inside `try/catch` or add `.catch(showError)`. |

## 3. Technical-debt plan

| Item | Findings | Owner | Target |
| --- | --- | --- | --- |
| Floating promises and sort in the web pages | W1–W9 | Page owners (Melih, Mürsel, Mehmet) | Final code freeze |
| Non-root API container, `RunAsync`, `Program` stub | B1–B3 | Mehmet | Final code freeze |
| Nullable warnings in tests, warnings as errors | B4–B6 | Mehmet (#114) | Final code freeze |
| Accepted findings | B7–B14 | – | Marked "Accepted" in SonarQube Cloud with the reason above |

## 4. How to reproduce

1. Push to `develop`, open a pull request into `develop`, or run **Actions → SonarQube → Run workflow** on `develop`.
2. The backend job builds the solution between `dotnet sonarscanner begin` and `end`, runs the unit and integration tests with OpenCover coverage, and uploads the result. The web job scans `web/src`.
3. Results appear on the dashboards above; the pull request decoration shows new issues on each pull request.
