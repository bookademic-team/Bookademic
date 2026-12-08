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
