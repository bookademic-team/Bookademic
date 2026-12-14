# Sprint 3 Retrospective

| Field | Value |
| --- | --- |
| Date | 14 December 2026 |
| Medium | Asynchronous: prepared by the Scrum Master from GitHub and the team chat (8–14 December), shared with the team for comments |
| Participants | Melih, Sıla, Mürsel, Mirac, Mehmet, Emir |
| Facilitator | Sıla (Scrum Master) |
| Sprint | Sprint 3 – MVP & CI/CD, release `v0.3.0-sprint3` |

The day-by-day record is in the [kick-off](2026-12-07-sprint3-kickoff.md), the stand-ups of [8](2026-12-08-standup.md), [9](2026-12-09-standup.md), [10](2026-12-10-standup.md), [11](2026-12-11-standup.md), [12](2026-12-12-standup.md) and [13 December](2026-12-13-standup.md) and in the [demo rehearsal](2026-12-13-demo-rehearsal.md).

## Sprint 3 in numbers

| Measure | Value |
| --- | --- |
| MVP stories | 16 of 16 merged into `develop` (US-01, 02, 04, 06, 07, 08, 09, 11, 12, 13, 14, 17, 18, 19, 20 and EN-04 CI) |
| Pull requests merged into `develop` | 26 (#101 … #134) |
| Tests | 725 of 725 passed (unit, integration with PostgreSQL 17, architecture) – see the [test report](../test-plan.md#7-sprint-3-test-report) |
| Line coverage | 98 % unit + integration (CI gate 50 %); 73.7 % unit tests only (course requirement 50 %) |
| Every member | at least 2 merged pull requests and their own stories (see [CONTRIBUTIONS.md](../../CONTRIBUTIONS.md)) |

## What went well

- **Every member delivered their own stories**, from their own GitHub account, through a reviewed pull request.
- **Reviews found real bugs before the merge:** the five skeleton points in #109 (SQL checksums, file numbering, seed rule, unit of work tests), numeric enum values that returned 500, race conditions in US-17 and US-18 (fixed with advisory locks), screens that a merge would have deleted (#126), and the unit-only coverage gap.
- **Sprint 2 action A1 worked:** the work others depended on (backend and frontend skeletons, CI) was done first, and the stories were built on it.
- **CI was in place from day 3.** Every pull request after #113 was built and tested automatically.
- **Clear merge order** for stacked pull requests was posted in the chat (#110 → #111 → #112 → #119 → #120 and others), so they were merged without breaking `develop`.

## What did not go well

**Main problem: the MVP was checked end to end only after the code freeze.** The Product Owner's walk through the demo journey on 13 December found that three screens were still placeholders, and on the same day Mirac found that unit-only coverage was 42.6 %. Both were fixed in time, but in pull requests after the freeze and in the last night before the submission.

Other problems:

| Problem | Effect | Example |
| --- | --- | --- |
| Everybody waited for one pull request | The stories started only on day 3 | Backend skeleton #109 merged on 9 December, 23:00 |
| The same bug in several pull requests | The same review comment four times | Numeric enum values: #110, #115, #117 (fixed in #124), US-12; a global fix was proposed for #114 but not done |
| Stacked branches fell behind `develop` | Conflicts in `web/src/App.jsx`; screens almost lost | #110–#112 were 26 commits behind; #126 removed two imports during a conflict resolution |
| Files uploaded through the GitHub web page into nested folders | Wrong project structure (a Sprint 1 problem again) | #118 `…/Booking/backend/tests/…` |
| A story that others depend on was opened late | US-20 could only use a stand-in engine | US-09 opened on 12 December; #123 merged on 13 December |
| The merge rule was not written in the repository | Discussion about who may merge | Team plan: "the PR owner merges"; `git-flow.md` does not say |
| Reviews were not shared evenly | One reviewer for most pull requests | Mürsel 14 reviews, Emir 0 |
| A test that depends on timing | `develop` was red once on 14 December, green again on re-run | `ConcurrencyTests.Twenty_parallel_POSTs…` |

## Action items for the Final sprint

| # | Action | Owner |
| --- | --- | --- |
| R1 | **Walk through the demo journey before the code freeze**, at the latest two days before the submission; the PO checks the "screen in the menu" DoD item in each story pull request | Melih; Sıla tracks |
| R2 | Unit-only coverage is checked in every CI run, not only at the end | Mehmet, Mirac |
| R3 | One global fix for numeric enum values (`JsonStringEnumConverter(allowIntegerValues: false)`) and the code style checks of #114 | Mehmet, Mürsel |
| R4 | Update stacked branches from `develop` every day; after a conflict, check the whole diff of the conflicted file | Everyone |
| R5 | Write the merge rule into `git-flow.md` (who may merge, "Create a merge commit", branch is kept) | Sıla |
| R6 | Every member reviews at least two pull requests of other members in each sprint; reviewers are set when the pull request is opened | Everyone; Sıla tracks |
| R7 | Stories that others depend on are opened first (in Sprint 3: US-09 before US-20) | Sıla, owners |
| R8 | Make the concurrency test stable on the CI runner (#11) | Mirac |
| R9 | Use GitHub Desktop or "Add file → Create new file" with the full path; check *Files changed* before asking for review | Everyone |
