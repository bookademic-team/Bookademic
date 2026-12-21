# E2E Acceptance Scenarios (Final)

| Field | Value |
|---|---|
| Owner | Melih – Product Owner & Requirements Engineer |
| Issue | [#138](https://github.com/bookademic-team/Bookademic/issues/138) · reviewer: Mirac |
| Automation | Mirac – Playwright suite in `web/e2e/` (one spec file per story, test title starts with the scenario ID) |
| Basis | Acceptance criteria in the [refined backlog](../sprint2/backlog.md), [SRS](../sprint2/srs.md) FRs, [OpenAPI](../api/openapi.yaml), [screen list](../ui-screens.md), [README demo journey](../../README.md#demo-journey-sprint-3-mvp) |
| Covers | The MVP demo journey (Sprint 3) and every Should story of the Final sprint (US-03, US-05, US-10, US-15, US-16, US-21, US-22, US-23) |

These scenarios are the acceptance tests of the product, written from the user's point of view. Each one is automated in Playwright against `docker compose up --build`. A story is accepted at the demo rehearsal only when its scenarios pass (Definition of Done, Final plan).

## 1. Conventions

- **Format:** Given / When / Then. `Given` steps that only prepare data may use the API (`POST /api/v1/...` with a token from `POST /auth/login`); every `When` step is done in the browser, as the user would do it.
- **IDs:** `E2E-<story>-<no>`, e.g. `E2E-16-01`. The Playwright test title starts with the ID so the test report links back to this file.
- **Users:** the seeded demo accounts (password `Demo1234!` for all, see [README – Demo users](../../README.md#demo-users)):

| Alias | Role | E-mail |
|---|---|---|
| Student | STUDENT | `demo.student1@ankarabilim.edu.tr` |
| Student 2 | STUDENT | `demo.student2@ankarabilim.edu.tr` |
| Instructor | INSTRUCTOR | `demo.instructor1@ankarabilim.edu.tr` |
| Assistant | RESEARCH_ASSISTANT | `demo.assistant1@ankarabilim.edu.tr` |
| Secretary | SECRETARY | `demo.secretary1@ankarabilim.edu.tr` |
| Admin | ADMIN | `demo.admin@ankarabilim.edu.tr` |

- **Test data is independent per run.** The seed has users only. Each run uses one run category `E2E-Scope-<runId>`. Student's eligibility for it (lab approval and training, B6) is prepared **once per run** by E2E-MVP-01, which is the Playwright setup project (§2, §3). Every other scenario creates its **own device in the run category** and its own hours on a weekday in the future, so scenarios do not depend on each other's data, and a run can be repeated on the same database.
- **Errors:** an API error appears in the UI as the English message chosen by its `code` (`web/src/api/client.js`, [ui-screens.md §8](../ui-screens.md)). A scenario checks the visible message, not the HTTP status.
- **Menu check (DoD):** every scenario that opens a screen opens it **from the menu**, not by typing the URL. This is the "screen can be opened from the menu" item of the Definition of Done.
- **Not covered here:** rules that are already fully covered by integration tests and have no visible effect in the UI (for example the database exclusion constraint under concurrent requests, FR-M2-04) are not repeated as E2E scenarios.

### Test data summary

| Data | Value | Created by |
|---|---|---|
| Users | the six demo accounts above | seed (`001_demo_users.sql`) |
| Run category | `E2E-Scope-<runId>`, one per run | setup project (E2E-MVP-01) |
| Device | `type = DEVICE`, `name = E2E Oscilloscope <runId>-<n>`, `category` = the run category, `location = Lab B-101` | B2 (API, as Assistant), one per scenario |
| Office hours | `OFFICE_HOUR`, Instructor, next Wednesday 10:00–12:00, `slotMinutes = 20`, `location = Room A-204` | B3 (API) |
| Training hours | `TRAINING`, Assistant, the run category, `slotMinutes = 20`, `location = Lab B-101`, today from the next full minute (see the note in §2) | B4 (API), once per run |
| Support hours | `SUPPORT`, Assistant, next Thursday 14:00–16:00, `slotMinutes = 20`, `location = Lab B-101` | B5 (API) |
| Lab reservation | the device of B2, next Friday 10:00–11:00, `purpose = E2E test` | B7 (UI or API, as Student) |
| Topic notes | "I need an oscilloscope for my project" (≥ 10 characters) | in the scenario |
| Maintenance reason | "Calibration of the probe" (5–500 characters) | E2E-16-01 |

If a day in the table falls on a weekday that already has hours of the same person in the database, the helper picks the next free weekday, because overlapping hours of the same host return 409 `SCHEDULE_OVERLAP`.

## 2. Shared steps (Background)

These steps are used by several scenarios. In Playwright they are helper functions in `web/e2e/support/`.

| Step | Meaning |
|---|---|
| **B1** Log in as *X* | Open `/login`, enter the e-mail and `Demo1234!` of *X*, submit; the home page shows *X*'s name and role. |
| **B2** A device exists | As Assistant, through the API: `POST /resources` with `type = DEVICE`, the run category (unless the scenario says otherwise), `location = Lab B-101`. Returns the resource id. |
| **B3** Office hours exist | As Instructor, through the API: `POST /office-hours` with `type = OFFICE_HOUR` on a future weekday, `slotMinutes = 20`. |
| **B4** Training hours exist | **Once per run**, in the setup project. As Assistant, through the API: `POST /office-hours` with `type = TRAINING`, the run category and today's weekday; `startTime` is the next full minute, or the end of the Assistant's last schedule today if that is later (reruns on the same database). |
| **B5** Support hours exist | As Assistant, through the API: `POST /office-hours` with `type = SUPPORT`. |
| **B6** Student is eligible for the device | **Once per run**, in the setup project (E2E-MVP-01, §3 steps 2–4): Student has an office-hour appointment (B3), Instructor granted a lab approval for the run category (US-13), Student completed training for the run category (US-14). Approval and training are per category, so Student can then reserve every device of the run category. |
| **B7** An approved lab reservation exists | B6 (setup project), then Student creates a lab reservation for the scenario's own device in the future (US-06) and Assistant approves it (US-08). |

> **Note for automation (training must have started) – decision (Mirac, review of #146): a near training slot, prepared once per run, no test-only seed.** Since the review of #120, a training can be recorded only after its start time, and a slot that has already started cannot be booked (C1). Waiting for a slot in every scenario does not work with the current code:
> - there is no endpoint to delete or end a schedule, and the same host's hours cannot overlap, so a second training schedule for the Assistant on the same day within one slot length returns 409 `SCHEDULE_OVERLAP`;
> - one slot holds one appointment and only one research assistant is seeded, so only one started training can be prepared per wait;
> - the *My office hours* time picker has `minuteStep = 5`, so "the next full minute" is possible only through the API, not in the UI.
>
> So B4 and B6 run once per run in a Playwright **setup project**: the helper creates the Assistant's training schedule for today through the API (B4), Student books its first slot through the API, and the helper waits until the slot has started. E2E-MVP-01 is that setup project, and every scenario that needs B6 or B7 depends on it.

## 3. MVP demo journey (Sprint 3 stories)

This is the main journey of the [README](../../README.md#demo-journey-sprint-3-mvp) (NFR-REL-08: three consecutive green runs). It runs as one test in this order, because each step uses the result of the step before. It is also the **setup project** of the run (§2): it prepares B4 and B6 for the run category, and every scenario that needs B6 or B7 runs after it.

**E2E-MVP-01 – From office hour to an approved lab reservation**

| Step | Story | Given / When / Then |
|---|---|---|
| 1 | US-17 | **Given** I am logged in as Instructor. **When** I open *My office hours* from the menu and add weekly office hours for a future weekday. **Then** the schedule is listed and its slots are generated. |
| 1b | US-17 | **Given** I am logged in as Assistant and a device of the run category exists (B2). **When** I open *My office hours* and add weekly training hours for the run category on a **future weekday**. **Then** the training schedule is listed with the category. (This step checks the form; the training recorded in step 4 uses the near slot of B4.) |
| 2 | US-18 | **Given** I am logged in as Student. **When** I open *Book appointment* from the menu, pick the Instructor's free slot and enter the topic "I need an oscilloscope for my project". **Then** the appointment is shown as `APPROVED`. |
| 3 | US-13 | **Given** I am logged in as Instructor. **When** I open *Lab approvals* from the menu, pick the day of the appointment and grant a lab approval for the run category with an end date in the future. **Then** the approval appears under "Approvals I granted" with the category and "Valid until" date. |
| 4 | US-14 | **Given** Student has booked the near training slot of B4, and it has started (see the note in §2). **When** I, as Assistant, open *Trainings* from the menu, pick today and click **Record training completed**. **Then** the student is listed under "Training authorizations" with the run category and a "Valid until" date, and the Instructor sees a `TRAINING_GRANTED` notification. |
| 5 | US-06 | **Given** I am logged in as Student. **When** I open *Reserve lab equipment* from the menu, pick the device and a future time range and submit. **Then** the reservation is shown as `PENDING`. |
| 6 | US-08 | **Given** I am logged in as Assistant. **When** I open *Lab requests* from the menu and approve the pending request. **Then** it disappears from the pending list, and Student sees a `RESERVATION_APPROVED` notification. |

**Error and empty states of the journey (NFR-USE-03)**

| ID | Story | Scenario |
|---|---|---|
| E2E-MVP-02 | US-06 | **Given** a device of **another category** exists (not the run category, B2 with its own `E2E-Other-<runId>-<n>`), so Student has **no** lab approval for its category. **When** Student submits a reservation for it. **Then** the page shows the lab-approval-required message and no reservation is created. |
| E2E-MVP-03 | US-06 | **Given** an approved reservation of the device exists (B7). **When** Student requests an overlapping time range on the same device. **Then** the page shows the slot-unavailable message (409 `SLOT_UNAVAILABLE` is returned whoever owns the first reservation). |
| E2E-MVP-04 | US-02 | **Given** I am logged in as Student. **When** I type the URL `/lab/requests`. **Then** the 403 page is shown, and *Lab requests* is not in my menu. |
| E2E-MVP-05 | US-12 | **Given** I am logged in as Student. **When** I open *Lab catalog* from the menu and filter by a category that does not exist. **Then** the empty state is shown, not an error. |
| E2E-MVP-06 | US-20 | **Given** Student has an office-hour appointment on a future date. **When** Secretary opens *Office hour cancellations* from the menu and cancels the Instructor's office hours for that date with a reason. **Then** the result says "1 appointment(s) cancelled, 1 student(s) notified", and Student sees an `OFFICE_HOUR_CANCELLED` notification. |

## 4. Should stories (Final)

### US-03 Assign roles to staff (Mehmet · #7 · FR-M1-05, FR-M1-06 · SCR-09)

**E2E-03-01 – Admin gives a new user a staff role**
- **Given** a new user has registered with a school e-mail (role `STUDENT`), and I am logged in as Admin.
- **When** I open the role management screen from the menu, find the user and change the role to `RESEARCH_ASSISTANT`.
- **Then** the user is listed with the new role.
- **And** when that user logs in, the menu shows the research assistant screens (*Trainings*, *Lab requests*, *Manage resources*) and not the student screens.

**E2E-03-02 – Only an admin can assign roles**
- **Given** I am logged in as Secretary.
- **Then** the role management screen is not in my menu, and opening its URL shows the 403 page.

### US-05 Usage report (Sıla · #9 · FR-M1-09 · SCR-09)

**E2E-05-01 – Secretary sees device and office-hour usage**
- **Given** an approved lab reservation exists (B7) and one office-hour appointment was cancelled in the same week, and I am logged in as Secretary.
- **When** I open the usage report from the menu and select a date range that contains them.
- **Then** the device row shows at least 1 reservation and a utilisation rate above 0, and the office-hour row shows the booked and cancelled counts.

**E2E-05-02 – Start date after end date**
- **Given** I am logged in as Secretary and the usage report is open.
- **When** I select a start date after the end date.
- **Then** a validation message is shown and no report is loaded.

**E2E-05-03 – Students cannot see the report**
- **Given** I am logged in as Student.
- **Then** the usage report is not in my menu, and opening its URL shows the 403 page.

### US-10 Weekly calendar (Emir · #14 · FR-M2-11 · SCR-02)

**E2E-10-01 – All my bookings in one list**
- **Given** Student has an office-hour appointment, a training appointment and a lab reservation in the same week, and Student 2 has a booking in the same week.
- **When** I, as Student, open *My calendar* from the menu and select that week.
- **Then** I see my three bookings in time order, each with its type label (appointment, training, lab reservation) and status.
- **And** Student 2's booking is not shown.

### US-15 Handover code and return (Mirac · #19 · FR-M3-09, FR-M3-10 · SCR-08)

**E2E-15-01 – Check-out with a code and return**
- **Given** an approved lab reservation exists (B7), and I am logged in as Assistant.
- **When** I open the reservation on the lab management screen and generate a handover code.
- **Then** a 6-digit code is shown.
- **When** I enter that code to check the device out.
- **Then** the reservation is shown as `CHECKED_IN`.
- **When** I record the return.
- **Then** the reservation is shown as `COMPLETED`.

**E2E-15-02 – Wrong code**
- **Given** a handover code was generated for an approved reservation.
- **When** I enter a different 6-digit code.
- **Then** the invalid-handover-code message is shown and the reservation stays `APPROVED`.

**E2E-15-03 – Code only for an approved reservation**
- **Given** a lab reservation is still `PENDING`.
- **Then** generating a handover code for it is not possible: the button is disabled or the page shows the invalid-state message.

### US-16 Put a device into maintenance (Melih · #20 · FR-M3-11 · *Manage resources*)

**E2E-16-01 – Maintenance cancels future reservations and notifies their owners**
- **Given** an approved lab reservation in the future exists for the device (B7), and I am logged in as Assistant.
- **When** I open *Manage resources* from the menu, choose **Start maintenance** on the device and enter the reason "Calibration of the probe".
- **Then** the page shows that 1 reservation was cancelled, and the device status is `MAINTENANCE`.
- **And** when Student logs in, *My reservations* shows the reservation as `CANCELLED`, and the notifications show a `RESERVATION_CANCELLED` message that names maintenance.

**E2E-16-02 – A device in maintenance cannot be reserved**
- **Given** the device is in maintenance and Student is eligible for its category.
- **When** Student opens *Reserve lab equipment* from the menu.
- **Then** the device is listed as "(under maintenance)" and cannot be selected, so no reservation can be created.
- **And** the device is not listed in the catalog when Student filters by a time interval (US-12).
- The API answer for a direct request (409 `RESOURCE_IN_MAINTENANCE`) has no visible effect in the UI, so it is covered by the integration tests of US-16, not here.

**E2E-16-03 – Reason is required**
- **Given** I am logged in as Assistant and the Start maintenance dialog is open.
- **When** I enter a reason shorter than 5 characters.
- **Then** the dialog shows a validation message and the device stays `AVAILABLE`.

**E2E-16-04 – Ending maintenance**
- **Given** the device is in maintenance.
- **When** I, as Assistant, choose **End maintenance** on the device.
- **Then** the device status is `AVAILABLE`, and Student can reserve it again.

### US-21 Redirect an appointment (Emir · #25 · FR-M4-08 · SCR-10)

**E2E-21-01 – Instructor redirects to a support hour**
- **Given** Student has an office-hour appointment with Instructor, Assistant has support hours with a free slot (B5), and I am logged in as Instructor.
- **When** I open *Today's appointments* from the menu, pick the day of the appointment, choose **Redirect to assistant** on Student's appointment and pick the support hours and the free slot.
- **Then** the old appointment is shown as `CANCELLED`.
- **And** when Student logs in, a new support appointment with the same topic is listed as `APPROVED`, and the notifications show an `APPOINTMENT_REDIRECTED` message.

**E2E-21-02 – No free slot**
- **Given** the support slot Instructor picked was booked by someone else in the meantime.
- **When** Instructor confirms the redirect.
- **Then** the no-available-slot message is shown and the original appointment stays `APPROVED`.

### US-22 Help appointment from a lab reservation (Mürsel · #26 · FR-M4-09 · SCR-10)

**E2E-22-01 – Student asks for help with an approved reservation**
- **Given** Student has an approved lab reservation (B7), Assistant has support hours with a free slot (B5), and I am logged in as Student.
- **When** I open my reservation, choose **Get help**, pick the support slot and enter a topic.
- **Then** a support appointment is listed as `APPROVED`, and it shows the device and the time of the reservation.
- **And** when Assistant opens *Today's appointments*, the appointment shows the same device and time.

**E2E-22-02 – Only for my own approved or checked-in reservation**
- **Given** Student's lab reservation is still `PENDING`.
- **Then** **Get help** is not offered for it.

### US-23 E-mail notifications (Sıla · #48 · FR-M1-10)

**E2E-23-01 – E-mail on approval**
- **Given** Student has a pending lab reservation, and the Mailpit inbox is empty.
- **When** Assistant approves the request on *Lab requests*.
- **Then** within 10 seconds the Mailpit inbox (`http://localhost:8025`, API `GET /api/v1/messages`) has one e-mail to `demo.student1@ankarabilim.edu.tr` about the approval.
- **And** Student also sees the in-app notification (US-04).

**E2E-23-02 – E-mail failure does not block the operation** *(NFR-REL-06)*
- **Given** the `mailpit` service is stopped.
- **When** Assistant approves a pending request.
- **Then** the request is approved and Student sees the in-app notification; only the e-mail is missing.
- This scenario changes the Docker environment, so it runs in a separate CI job or is checked manually and recorded in the test report.

## 5. Traceability

| Story | Owner | Scenarios | FR |
|---|---|---|---|
| US-02, US-04, US-06, US-08, US-12, US-13, US-14, US-17, US-18, US-20 | Sprint 3 owners | E2E-MVP-01 … E2E-MVP-06 | FR-M1-04, FR-M1-07, FR-M1-08, FR-M2-01, FR-M2-03, FR-M2-04, FR-M2-05, FR-M2-07, FR-M3-03 … FR-M3-08, FR-M4-01 … FR-M4-03, FR-M4-07 |
| US-03 | Mehmet | E2E-03-01, E2E-03-02 | FR-M1-05, FR-M1-06 |
| US-05 | Sıla | E2E-05-01 … E2E-05-03 | FR-M1-09 |
| US-10 | Emir | E2E-10-01 | FR-M2-11 |
| US-15 | Mirac | E2E-15-01 … E2E-15-03 | FR-M3-09, FR-M3-10 |
| US-16 | Melih | E2E-16-01 … E2E-16-04 | FR-M3-11 |
| US-21 | Emir | E2E-21-01, E2E-21-02 | FR-M4-08 |
| US-22 | Mürsel | E2E-22-01, E2E-22-02 | FR-M4-09 |
| US-23 | Sıla | E2E-23-01, E2E-23-02 | FR-M1-10 |

Every Should story has at least one scenario, as the Definition of Done of the Final sprint requires. Story owners may add scenarios for their own story in the same format; the PO checks them in the PR review. The results (passed, failed, skipped, with the run link) go to the Final test report in the [test plan](../test-plan.md).

## 6. Open points

| # | Point | Owner |
|---|---|---|
| O1 | Preparing a training that has already started: **decided** in the review of #146 – a near training slot, prepared once per run in the setup project (§2 note). No test-only seed. | Mirac (done) |
| O2 | Route names of the new screens (US-03, US-05, US-15, US-22) are chosen by the story owner; the scenarios refer to the menu item, not to the URL. Done: US-10 *My calendar* (#148), US-21 **Redirect to assistant** on *Today's appointments* (#149), US-16 buttons on *Manage resources* (#147). | Story owners |
| O3 | E2E-23-02 stops a container; it needs a separate CI job or a manual run. | Mirac, Mehmet |
