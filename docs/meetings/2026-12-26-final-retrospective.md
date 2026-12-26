# Final Retrospective

| Field | Value |
| --- | --- |
| Date | 26 December 2026 (answers in the team chat from 01:14 to 21:51) |
| Medium | Asynchronous: every member answered three questions in the team chat; the Scrum Master added the numbers from GitHub and the follow-up of the Sprint 3 actions |
| Participants | Melih, Sıla, Mürsel, Mirac, Mehmet, Emir |
| Facilitator | Sıla (Scrum Master) |
| Sprint | Final – quality and release, release `v1.0.0` |

The day-by-day record is in the [Final planning](2026-12-18-final-planning.md), the stand-ups of [21](2026-12-21-standup.md), [22](2026-12-22-standup.md), [23](2026-12-23-standup.md) and [24 December](2026-12-24-standup.md) and in the [demo rehearsal](2026-12-24-demo-rehearsal.md).

The three questions were: *What went well? What was hard or could have been better? What would you do differently in the next project?*

## Final sprint in numbers

| Measure | Value |
| --- | --- |
| Should stories | 8 of 8 merged into `develop` (US-03, US-05, US-10, US-15, US-16, US-21, US-22, US-23), plus US-17 and US-18 fixes |
| Pull requests merged into `develop` | 34 (#146 … #186, without this record's #183), all with at least one approving review |
| Tests | 987 of 987 backend tests and 11 of 11 E2E tests passed – see the [Final test report](../test-plan.md) (#181) |
| Line coverage | 98.0 % unit + integration (CI gate 50 %); 68.2 % unit tests only (course requirement 50 %) |
| Quality | SonarQube Cloud on every pull request, warnings as errors and `dotnet format` in CI, [technical-debt report](../quality/technical-debt.md) |
| Reviews | Mirac 10, Melih 10, Mürsel 9, Emir 5, Mehmet 5, Sıla 0 pull requests reviewed (approve or request changes) |

## Answers

### Melih (Product Owner)

- **Went well:** Every pull request was reviewed against the SRS and the OpenAPI contract, so mistakes were caught before the merge (Mirac found two errors in Melih's SRS changes). The demo rehearsal on 24 December with an empty database found a real bug (students could not book a training hour) before the freeze, fixed in #180. CI, E2E and SonarQube stayed green on `develop`.
- **Hard:** Too many pull requests in the last two days, so the review and merge order got mixed up. Some E2E tests do a step through the API, so a missing option in the UI was missed. `studentName`/`hostName` are in the OpenAPI contract but were never filled by the backend, and nobody noticed until the rehearsal. SonarQube findings in his own pages showed up only after the merge.
- **Next time:** Rehearse the demo one week before the freeze. Write the E2E test of the main journey through the UI from start to end. Open smaller pull requests earlier. Run SonarQube before opening the pull request.

### Sıla (Scrum Master)

- **Went well:** Planning in writing without a meeting worked: every Issue had an owner, a reviewer and a due date, and the status messages with the merge order kept everyone on the same page. Sprint 3 action R1 was done: the demo was rehearsed before the freeze. Both of her stories (US-05, US-23) were merged before the story deadline with green CI.
- **Hard:** She reviewed no pull request in this sprint, so she did not meet action R6 herself. Her files were uploaded through the GitHub web page, so the first CI run was the first build: in #151 three integration tests returned 500 because the reservation time is the `period` range, not a `StartsAt` column. The stand-up records were written at the end of the sprint instead of each day.
- **Next time:** Write each stand-up record on the same day. Take review requests like every other member. Build and run the tests locally before asking for a review.

### Mürsel (Lead Architect)

- **Went well:** The Issue → branch → pull request → approval workflow became a routine. Writing down the merge order in advance (#161 → #169 → #165 → #162 → #168) let the team move on without waiting for each other. Reviews found real problems: Melih's notes on #174 and #176, the E2E error in #162, and the test fix Mehmet suggested for #161. With the E2E tests in CI, big UI changes such as the theme (#173) and *My office hours* (#177) could be made with more confidence.
- **Hard:** The same files caused conflicts: `openapi.yaml`, `story-mapping.md` and the README (#162 and #171). CI was sometimes red without a real bug or because of a rare case (the E2E tests fail close to midnight, and `ConcurrencyTests` can hit a deadlock); time was lost until the causes were found. On his side: a test he added to #161 was wrong and failed in CI, and he merged #174 without updating it from `develop`, so the code style check ran only after the merge.
- **Next time:** One person raises the contract version at merge time, instead of every pull request raising it. Every pull request is updated from the current `develop` before it is merged. Save the log of a red CI run before running it again.

### Mirac (QA)

- **Went well:** The review and approve cycle was fast. The Final test report, the E2E scenarios and the US-15 pull request were ready before the freeze.
- **Hard:** In the last days the pull requests piled on top of each other (#146, #157/#158, #177). Until the merge order of dependent pull requests and the ownership of tests such as E2E-03 were clear, there was waiting.
- **Next time:** Decide task ownership and merge order at the start of the sprint, and write the test report during the sprint instead of at the end.

### Mehmet (DevOps)

- **Went well:** SonarQube was set up and its findings were cleaned up. The format and warning checks were added to CI, and `develop` stayed green with them. Reviews caught real gaps.
- **Hard:** The pull requests piled up in the last days, and the same files (README, `openapi.yaml`, `story-mapping.md`) conflicted. `ConcurrencyTests` was sometimes red without a reason, and the jobs had to be re-run.
- **Next time:** Set up SonarQube and the format check in the first sprint, fix an unstable test as soon as it is seen, and keep pull requests smaller.

### Emir (Implementation)

- **Went well:** The work was finished on time and the reviews were fast.
- **Hard:** Dependent pull requests and conflicts. The E2E setup could have been ready earlier.
- **Next time:** Open smaller pull requests, and set up CI and E2E from the start.

## Common themes

| Theme | Named by | Example |
| --- | --- | --- |
| **Pull requests piled up in the last two days** | Melih, Mürsel, Mirac, Mehmet, Emir | 16 pull requests merged between 22:06 on 23 December and 03:48 on 24 December |
| **Conflicts in the same shared files** | Mürsel, Mehmet, Emir | `openapi.yaml`, `story-mapping.md`, README (#162, #171); `ApiFactory.cs`, `BookingModule.cs`, `appsettings.json` (#161, #169) |
| **Unstable tests cost time** | Mürsel, Mehmet, Melih | `ConcurrencyTests` deadlock (three times in the Final sprint, fixed in #182); E2E close to midnight; the US-18 test on Mondays 10:00–12:00 |
| **Reviews caught real problems** | Melih, Mürsel, Mehmet, Mirac | Two SRS errors, the E2E error in #162, the #161 test, the notes on #174 and #176 |
| **Quality tools came late** | Melih, Mehmet, Emir | SonarQube and the format check only in the last sprint; E2E in CI from 23 December |
| **E2E through the API hides UI gaps** | Melih | Training hour not bookable in the UI (#180); names never filled |

## Sprint 3 actions – follow-up

| # | Action | Result |
| --- | --- | --- |
| R1 | Walk through the demo before the code freeze | **Done:** 24 December, one day before the freeze ([record](2026-12-24-demo-rehearsal.md)) |
| R2 | Unit-only coverage in every CI run | **Done:** shown in the run summary of every CI run (68.2 % at the end of the sprint) |
| R3 | Global fix for numeric enum values; code style checks | **Done:** #164 and #168 |
| R4 | Update branches from `develop` every day | **Partly:** #174 was merged without an update, and conflicts came back in shared files |
| R5 | Merge rule in `git-flow.md` | **Done** in this record's pull request ([§3](../sprint1/git-flow.md#3-from-issue-to-merge)) |
| R6 | Every member reviews at least two pull requests | **Partly:** five members did (5–10 each); Sıla did not |
| R7 | Stories that others depend on first | **Partly:** E2E scenarios (#146) merged on 22 December, but the Playwright setup (#156) and SonarQube (#159) were merged only on the last story day |
| R8 | Make the concurrency test stable (#11) | **Done on the last day:** the cause was a PostgreSQL deadlock (`40P01`); [#182](https://github.com/bookademic-team/Bookademic/pull/182) answers 409 instead of 500 (merged 26 December). It failed once more on #183 before that fix was in the branch |
| R9 | No nested folders from web uploads | **Done:** no wrong project structure in the Final sprint |

## Lessons for the next project

| # | Lesson | Comes from |
| --- | --- | --- |
| L1 | Set up CI, the code style checks, SonarQube and the E2E framework in the first sprint, not the last | Mehmet, Emir, Melih |
| L2 | Decide owners, reviewers and the merge order of dependent work at the start of the sprint | Mirac, Mürsel |
| L3 | Open small pull requests early; the story deadline is not the day to open them | Everyone |
| L4 | Update a branch from `develop` right before the merge; one person changes shared files such as the contract version | Mürsel |
| L5 | Rehearse the demo one week before the freeze, and test the main journey through the UI | Melih |
| L6 | Fix an unstable test when it is first seen, and save the log of a red run before re-running it | Mehmet, Mürsel |
| L7 | Write records, test reports and reviews during the sprint, not at the end | Mirac, Sıla |
