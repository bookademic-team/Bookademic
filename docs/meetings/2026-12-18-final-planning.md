# Final sprint planning – 18 and 19 December 2026

| Field | Value |
| --- | --- |
| Date | Friday, 18 December 2026 (14:33 – 23:51) and Saturday, 19 December 2026 (23:11), team chat |
| Medium | Asynchronous: WhatsApp team chat and GitHub; no separate meeting |
| Participants | Melih, Sıla, Mürsel, Mirac, Mehmet, Emir |
| Recorded by | Sıla (Scrum Master) |
| Sprint goal | Final – quality and release: the remaining Should stories, E2E tests, SonarQube and technical-debt report, `v1.0.0`, live demo and architectural defense; submission on 27 December |

## Starting point

On 18 December (14:33) Melih wrote that there were 9 days left until the submission and that nothing had been merged since 14 December. Open at that time:

- 8 Should stories (24 story points): US-03, US-05, US-10, US-15, US-16, US-21, US-22, US-23
- E2E tests: none yet
- SonarQube analysis and technical-debt report: not started

Melih proposed a short planning and offered, as Product Owner, to write the E2E acceptance scenarios and to do the acceptance check of every Final pull request. The team agreed to plan without a meeting: the Scrum Master shared a written team plan (17:54) and everyone confirmed their part in the chat.

## Decisions

| # | Decision | Source |
| --- | --- | --- |
| D1 | One owner per story and per quality task, with a reviewer and a due date in the Issue (table below) | Team plan, 18 Dec 17:54 |
| D2 | US-16 moves to Melih and US-22 to Mürsel (both Issues edited) | Team plan; Melih 23:51 |
| D3 | The work that others depend on comes first: E2E scenarios (#138), Playwright setup (#139) and the first SonarQube scan (#140), all by 20 December (Sprint 3 action R7) | Sıla, 19 Dec 23:11 |
| D4 | US-16 follows the backlog and FR-M3-11: future `PENDING`/`APPROVED` reservations of the device become `CANCELLED`, their owners get `RESERVATION_CANCELLED`, the response returns the number of cancelled reservations, and a new request for a device in maintenance gets 409. Melih adds a method to `IBookingEngine`; Mürsel reviews it as owner of M2 | Melih, 23:51 |
| D5 | Merge rule from the plan: the pull request owner merges after the approval; if the owner has not merged 12 hours after the approval, the reviewer may merge (Sprint 3 action R5; the final rule in [git-flow.md](../sprint1/git-flow.md#3-from-issue-to-merge) has no 12-hour limit) | Team plan |

## Plan

| Issue | Work | Owner | Reviewer | Due |
| --- | --- | --- | --- | --- |
| [#138](https://github.com/bookademic-team/Bookademic/issues/138) | E2E acceptance scenarios | Melih | Mirac | 20 Dec |
| [#139](https://github.com/bookademic-team/Bookademic/issues/139) | Playwright setup, E2E tests in CI | Mirac | Mehmet | 20 Dec |
| [#140](https://github.com/bookademic-team/Bookademic/issues/140) | SonarQube analysis and technical-debt report | Mehmet | Mürsel | 20 Dec (first scan) |
| [#7](https://github.com/bookademic-team/Bookademic/issues/7) | US-03 assign roles to staff | Mehmet | Mürsel | 23 Dec |
| [#9](https://github.com/bookademic-team/Bookademic/issues/9) | US-05 usage report | Sıla | Melih | 23 Dec |
| [#14](https://github.com/bookademic-team/Bookademic/issues/14) | US-10 weekly calendar | Emir | Melih | 23 Dec |
| [#19](https://github.com/bookademic-team/Bookademic/issues/19) | US-15 handover code and return | Mirac | Mürsel, Melih | 23 Dec |
| [#20](https://github.com/bookademic-team/Bookademic/issues/20) | US-16 device maintenance | Melih | Mirac, Mürsel | 23 Dec |
| [#25](https://github.com/bookademic-team/Bookademic/issues/25) | US-21 redirect to an assistant | Emir | Mirac | 23 Dec |
| [#26](https://github.com/bookademic-team/Bookademic/issues/26) | US-22 help appointment from a lab reservation | Mürsel | Emir | 23 Dec |
| [#48](https://github.com/bookademic-team/Bookademic/issues/48) | US-23 e-mail notifications | Sıla | Mehmet | 23 Dec |
| [#141](https://github.com/bookademic-team/Bookademic/issues/141) | ADR-0006 login rate limiting | Mürsel | Mehmet | 23 Dec |
| [#114](https://github.com/bookademic-team/Bookademic/issues/114) | Warnings as errors, `.editorconfig`, format check | Mehmet | Mürsel | 23 Dec |
| [#142](https://github.com/bookademic-team/Bookademic/issues/142) | Final integration and E2E test report | Mirac | Mürsel | 26 Dec |
| [#143](https://github.com/bookademic-team/Bookademic/issues/143) | Architecture defense document | Mürsel | – | 26 Dec |
| [#144](https://github.com/bookademic-team/Bookademic/issues/144) | Final stand-ups, retrospective and contributions | Sıla | Mirac | 26 Dec |
| [#145](https://github.com/bookademic-team/Bookademic/issues/145) | Release `v1.0.0` | Mürsel | Sıla | 26 Dec |

All Issues are in the [Final milestone](https://github.com/bookademic-team/Bookademic/milestone/4) (due 27 December).

## Timeline

| Date | Step |
| --- | --- |
| 20 Dec | E2E scenarios, Playwright setup and first SonarQube scan |
| 23 Dec, 23:59 | Last day for story pull requests |
| 24 Dec | Demo rehearsal |
| 25 Dec, 12:00 | Code freeze: after this only bug fixes |
| 26 Dec | Release `v1.0.0` (`develop` → `main`) |
| 27 Dec | Submission on Teams |
