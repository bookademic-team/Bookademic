# Demo rehearsal – 24 December 2026 (Final)

| Field | Value |
| --- | --- |
| Date | Thursday, 24 December 2026, results posted at 20:14 |
| Medium | Asynchronous: Product Owner run on `develop`, results posted in the team chat |
| Run by | Melih (Product Owner) |
| Recorded by | Sıla (Scrum Master) |
| Basis | [README – Demo journey](../../README.md#demo-journey-sprint-3-mvp) with the [Final stories](../../README.md#final-stories-in-the-demo), and the [E2E acceptance scenarios](../test/e2e-scenarios.md) |

This rehearsal is Sprint 3 action R1: the demo journey is walked through **before** the code freeze (25 December, 12:00), not after it as in Sprint 3.

Melih started `develop` with an empty database (`docker compose down -v`, then `docker compose up --build`) and used the synthetic demo users.

## Result

The whole demo journey of the README and the Final stories work in the browser:

| Area | Checked |
| --- | --- |
| Demo journey | US-11, US-17, US-18, US-13, US-14, US-06, US-08 |
| Final stories | US-15 (handover code, check-in, return), US-16 (maintenance cancelled the future reservations; device `AVAILABLE` again after the end), US-04 and US-23 (Mailpit received 3 e-mails), US-20, US-05 (report numbers correct), US-03 |
| UI | Theme and dark mode (#173) |

## Findings

| # | Finding | Story | Owner | Severity | Decision |
| --- | --- | --- | --- | --- | --- |
| 1 | A student could not book a training hour in the browser: *Book appointment* had no "Training hour" option. The E2E test did this step through the API, so it was missed | US-18, US-14 | Emir (page), fixed by Melih | Blocking for the demo | One-line fix [#180](https://github.com/bookademic-team/Bookademic/pull/180), reviewed by Emir, merged 19:04 |
| 2 | Names are not shown: "Student 00000000" and "Host 00000000" instead of the student's and the host's name (*Lab approvals*, *Trainings*, *Today's appointments*, home page, day cancellation). The OpenAPI contract has `studentName` and `hostName`, but the backend does not fill them. The usage report shows names correctly, because it reads them inside M1 | US-13, US-14, US-20, US-21 | Mürsel (M4) | Visible in the demo | Mirac and Melih (20:16 – 20:19): `Appointment` and `OfficeHourSchedule` before the freeze if the pull request is open by 10:00 on 25 December; lab approvals, trainings and lab requests need a contract change and wait until after `v1.0.0`. No pull request was opened before the freeze, so the whole fix moved to after `v1.0.0` |
| 3 | A training can be marked completed only after it has started | US-14 | – | Demo tip | In the demo the research assistant puts the training hour a few minutes later (same as in Sprint 3) |

## Also found on the same day

- **`ConcurrencyTests`** (Melih, 20:21 – 20:26): the SonarQube backend job on `dde35e1` (#179, only `srs.md` changed) failed in `Twenty_parallel_engine_calls_with_shifted_overlapping_intervals_leave_no_overlap` and passed on re-run (run 51632683753). Mirac added it to the Final test report (§8.7); the cause is a PostgreSQL deadlock, fixed in [#182](https://github.com/bookademic-team/Bookademic/pull/182) (409 instead of 500).
- **SRS** (Melih, 19:20): [#179](https://github.com/bookademic-team/Bookademic/pull/179) added the Final changes to the SRS (login 429, own role, last-day rule and `EXPIRED`, 5 code attempts, no handover in maintenance), reviewed by Mirac.

## What we learned

- Walking through the demo **before** the freeze worked: the only blocking finding was fixed and reviewed the same evening.
- An E2E test that sets up a step through the API does not prove that the screen can do it. The main journey should be tested through the UI from start to end.
- A contract field that the backend never fills is not caught by contract-based tests; the demo found it.
