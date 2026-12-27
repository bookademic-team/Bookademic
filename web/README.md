# Bookademic web

React + Vite + Ant Design frontend.

## Run
    cd web
    npm ci
    npm run dev    # http://localhost:5173

## Config
`VITE_API_BASE_URL` sets the API address (default `http://localhost:8080/api/v1`). Put it in `web/.env.local`, e.g.:

    VITE_API_BASE_URL=http://localhost:8080/api/v1

## Checks
    npm run build
    npm run lint

## Docker
From the repo root: `docker compose up --build`, then open http://localhost:5173

## E2E tests
Playwright tests of the [acceptance scenarios](../docs/test/e2e-scenarios.md), in `web/e2e/`. They run against the whole app:

    docker compose up --build -d     # repo root, with LOGIN_PERMIT_LIMIT=1000 in .env (see below)
    cd web
    npm ci
    npx playwright install chromium  # once
    npm run e2e                      # all tests
    npm run e2e -- us-10             # one file (the setup project runs first)
    npx playwright show-report

**Login limit.** The API allows 5 login attempts per minute and IP (ADR-0006) and the tests log in more often. Before
`docker compose up`, put `LOGIN_PERMIT_LIMIT=1000` in `.env` at the repo root (copy `.env.example`), otherwise they fail with 429.

CI runs them on every pull request (job *E2E (Playwright)*); the HTML report is the artifact `playwright-report`.

**Setup project.** `mvp-01-journey.setup.js` (E2E-MVP-01) runs before every spec and makes Student eligible (lab approval
and training) for the run category in `process.env.E2E_RUN_CATEGORY`, which `playwright.config.js` sets. The training must
have started before it can be recorded, so the setup takes about a minute on a new database. A second run on the same day
waits until the training hours of the run before it are over, up to 20 minutes; `docker compose down -v` gives a new
database.

**Add a test**
- One file per story: `web/e2e/us-<no>-<name>.spec.js`; the test title starts with the scenario ID, e.g. `E2E-16-01 – …`.
- Prepare the *Given* data through the API (`support/api.js`), and do every *When* step in the browser (`support/ui.js`).
- Create your own device with `category: process.env.E2E_RUN_CATEGORY`; Student can reserve it at once.
- Do not add hours for the Assistant today: they can block the training slot of the next run. `freeTime()` finds a free
  time on another day, and skips the days on which Student already has an appointment (one per host and day, US-18).

## Screens and owners
| Path | Story | Owner | Roles |
|---|---|---|---|
| /register | US-01 | Mehmet | public |
| /login | US-02 | Mehmet | public |
| /notifications | US-04 | Mehmet | everyone |
| /my-reservations | US-09 | Sıla | STUDENT |
| /calendar | US-10 | Emir | STUDENT |
| /lab | US-12 | Sıla | STUDENT |
| /lab/reserve | US-06 | Mürsel | STUDENT |
| /lab/requests | US-08, US-15 (handover) | Mürsel, Mirac | RESEARCH_ASSISTANT, ADMIN |
| /lab-approvals | US-13 | Melih | INSTRUCTOR |
| /trainings | US-14 | Melih | RESEARCH_ASSISTANT |
| /resources/manage | US-11 | Melih | RESEARCH_ASSISTANT, ADMIN |
| /office-hours/weekly | US-17 | Emir | INSTRUCTOR, RESEARCH_ASSISTANT |
| /office-hours/book | US-18 | Emir | STUDENT |
| /office-hours/today | US-19, US-21 (redirect) | Emir | INSTRUCTOR, RESEARCH_ASSISTANT |
| /office-hours/cancellations | US-20 | Mirac | SECRETARY, ADMIN |
