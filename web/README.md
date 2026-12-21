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
| /lab/requests | US-08 | Mürsel | RESEARCH_ASSISTANT, ADMIN |
| /lab-approvals | US-13 | Melih | INSTRUCTOR |
| /trainings | US-14 | Melih | RESEARCH_ASSISTANT |
| /resources/manage | US-11 | Melih | RESEARCH_ASSISTANT, ADMIN |
| /office-hours/weekly | US-17 | Emir | INSTRUCTOR, RESEARCH_ASSISTANT |
| /office-hours/book | US-18 | Emir | STUDENT |
| /office-hours/today | US-19, US-21 (redirect) | Emir | INSTRUCTOR, RESEARCH_ASSISTANT |
| /office-hours/cancellations | US-20 | Mirac | SECRETARY, ADMIN |
