import { defineConfig, devices } from '@playwright/test';
/* global process */

// E2E tests (#139) against `docker compose up --build`: web :5173, API :8080. How to run: web/README.md.
//
// One run category per run (docs/test/e2e-scenarios.md, §2). The setup project (E2E-MVP-01) makes Student eligible for it;
// every other test creates its own device in it. It is set here, in the main process, because every worker inherits the
// environment of the main process, but not what another worker sets. Workers load this file too, so they are left out.
// With --no-deps the setup project does not run: the category is not set, and a spec that needs it prepares its own.
const isWorker = process.env.TEST_WORKER_INDEX !== undefined;
if (!isWorker && !process.argv.includes('--no-deps')) {
  process.env.E2E_RUN_CATEGORY ??= `E2E-Scope-${Date.now().toString(36).toUpperCase()}`;
}

export default defineConfig({
  testDir: './e2e',
  // The demo accounts are shared and a student may have one appointment per host and day, so tests run one by one.
  workers: 1,
  forbidOnly: !!process.env.CI,
  timeout: 60_000,
  expect: { timeout: 10_000 },
  reporter: [['list'], ['html', { open: 'never' }]],
  use: {
    actionTimeout: 15_000,
    ...devices['Desktop Chrome'],
    baseURL: process.env.E2E_BASE_URL ?? 'http://localhost:5173',
    locale: 'en-GB',
    timezoneId: 'Europe/Istanbul',
    screenshot: 'only-on-failure',
    trace: 'retain-on-failure',
  },
  projects: [
    { name: 'setup', testMatch: '**/*.setup.js' },
    { name: 'e2e', testMatch: '**/*.spec.js', dependencies: ['setup'] },
  ],
});
