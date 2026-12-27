// US-15 (#19) Handover code and return – E2E-15-01 … E2E-15-03 (docs/test/e2e-scenarios.md), Mirac.
// Each test creates its own device in the run category, for which the setup project made Student eligible (B6).
import { expect, test } from '@playwright/test';
import { apiAs, USERS } from './support/api.js';
import { dayStart, MINUTE_MS } from './support/time.js';
import { openMenu, rows, signIn } from './support/ui.js';
/* global process */

/** B7: a lab reservation of Student next week, approved or still PENDING. Returns the name of its device. */
async function reserve(request, scenario, { approve }) {
  const category = process.env.E2E_RUN_CATEGORY;
  test.skip(!category, 'Needs the setup project (E2E_RUN_CATEGORY): run without --no-deps.');
  const [student, assistant] = await Promise.all([USERS.student, USERS.assistant].map((u) => apiAs(request, u)));

  const name = `E2E Oscilloscope ${category.replace('E2E-Scope-', '')}-${scenario}-${Date.now().toString(36)}`;
  const device = await assistant.post('/resources', { name, type: 'DEVICE', category, location: 'Lab E2E' });
  const from = dayStart(7).getTime() + 10 * 60 * MINUTE_MS;
  const reservation = await student.post('/reservations', {
    resourceId: device.id, startsAt: new Date(from).toISOString(),
    endsAt: new Date(from + 60 * MINUTE_MS).toISOString(), purpose: 'E2E test',
  });
  if (approve) await assistant.post(`/reservations/${reservation.id}/approve`);
  return name;
}

/** Assistant opens the lab management screen with every reservation. Returns the row of the device. */
async function openRequest(browser, device) {
  const page = await signIn(browser, USERS.assistant);
  await openMenu(page, 'Lab requests');
  await page.getByRole('switch').click(); // "Only pending requests" off
  const row = rows(page, device);
  // The table has pages of 10; the reservation can be on a later one.
  await expect(page.locator('.ant-table-tbody tr.ant-table-row').first()).toBeVisible();
  await expect(async () => {
    if ((await row.count()) === 0) await page.locator('.ant-pagination-next:not(.ant-pagination-disabled)').click({ timeout: 500 });
    await expect(row).toHaveCount(1, { timeout: 500 });
  }).toPass();
  return { page, row };
}

async function generateCode(page, row) {
  await row.getByRole('button', { name: 'Hand over' }).click();
  const dialog = page.getByRole('dialog', { name: 'Hand over the device' });
  await dialog.getByRole('button', { name: 'Generate code' }).click();
  const shown = dialog.getByTestId('handover-code');
  await expect(shown).toHaveText(/^\d{6}$/);
  return { dialog, code: await shown.textContent() };
}

test('E2E-15-01 – Check-out with a code and return', async ({ browser, request }) => {
  const { page, row } = await openRequest(browser, await reserve(request, '1501', { approve: true }));

  const { dialog, code } = await generateCode(page, row);
  await dialog.getByLabel('Handover code').fill(code);
  await dialog.getByRole('button', { name: 'Check out' }).click();
  await expect(row).toContainText('CHECKED_IN');

  await row.getByRole('button', { name: 'Record return' }).click();
  await page.getByRole('button', { name: 'Record', exact: true }).click();
  await expect(row).toContainText('COMPLETED');
});

test('E2E-15-02 – Wrong code', async ({ browser, request }) => {
  const { page, row } = await openRequest(browser, await reserve(request, '1502', { approve: true }));

  const { dialog, code } = await generateCode(page, row);
  await dialog.getByLabel('Handover code').fill(code === '000000' ? '000001' : '000000');
  await dialog.getByRole('button', { name: 'Check out' }).click();
  await expect(dialog.getByText('The check-out code is invalid or has expired.')).toBeVisible();

  await dialog.getByRole('button', { name: 'Close' }).last().click();
  await expect(row).toContainText('APPROVED');
});

test('E2E-15-03 – Code only for an approved reservation', async ({ browser, request }) => {
  const { row } = await openRequest(browser, await reserve(request, '1503', { approve: false }));

  await expect(row).toContainText('PENDING');
  await expect(row.getByRole('button', { name: 'Approve' })).toBeVisible();
  await expect(row.getByRole('button', { name: 'Hand over' })).toHaveCount(0);
});
