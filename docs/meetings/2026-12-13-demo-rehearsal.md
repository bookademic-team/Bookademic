# Demo rehearsal – 13 December 2026 (Sprint 3)

| Field | Value |
| --- | --- |
| Date | Sunday, 13 December 2026, 18:40 |
| Medium | Asynchronous: Product Owner check on `develop`, results posted in the team chat |
| Run by | Melih (Product Owner) |
| Recorded by | Sıla (Scrum Master) |
| Basis | [README – Demo journey (Sprint 3 MVP)](../../README.md#demo-journey-sprint-3-mvp) and the Definition of Done ("if the story has a screen, it can be opened from the menu") |

The Product Owner went through the demo journey of the README on `develop` as it was at 18:40, with the synthetic demo users.

## Findings

| # | Finding | Story | Owner | Severity |
| --- | --- | --- | --- | --- |
| 1 | `/lab/reserve` and `/lab/requests` were still placeholder pages. The backend was complete, but steps 5 and 6 of the demo journey could not be shown in the browser, and the DoD item "screen can be opened from the menu" was not met | US-06, US-08 | Mürsel | Blocking for the demo |
| 2 | `/register` was still a placeholder page | US-01 | Mehmet | Blocking for the demo |
| 3 | `/office-hours/cancellations` was a placeholder until #123 was merged | US-20 | Mirac | Solved by the merge of #123 the same evening |
| 4 | A training cannot be recorded before its start time (rule from the review of #120). For the demo, the student books a training slot a few minutes later, and the research assistant clicks "Record training completed" once that time has come | US-14 | – | Demo tip, no change |

The PO asked the team to choose: add the missing screens on the same day, or show steps 5 and 6 through the API (Swagger or Postman) in the demo.

## Decision and follow-up

The team chose to add the screens before the release:

| Finding | Pull request | Merged |
| --- | --- | --- |
| 1 | [#132](https://github.com/bookademic-team/Bookademic/pull/132) US-06/US-08 lab reservation and lab requests screens (Mürsel; reviewed by Mirac and Sıla) | 14 December, 11:08 |
| 2 | [#134](https://github.com/bookademic-team/Bookademic/pull/134) register page and new sign-in screen (Mehmet; reviewed by Mürsel) | 14 December, 12:50 |
| 3 | [#123](https://github.com/bookademic-team/Bookademic/pull/123) US-20 | 13 December, 18:46 |

The demo journey in the README also got the rows for US-12 (`/lab`) and US-09 (`/my-reservations`) (#107).

## What we learned

- A full walk through the demo journey should happen before the code freeze, not after it. Then missing screens are found while there is still time for a normal review.
- The Definition of Done item "screen can be opened from the menu" must be checked for each story in its own pull request, not only at the end.
