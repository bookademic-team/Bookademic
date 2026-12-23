// US-03 (#7) Assign roles to staff – E2E scenarios E2E-03-01 and E2E-03-02 (docs/test/e2e-scenarios.md), Mehmet.
// Runs against `docker compose up --build` (web :5173, API :8080) with the seeded demo users.
// "Given" data is prepared through the API with a unique user per run; every "When" step is done in the browser.
import { expect, test } from '@playwright/test';
/* global process */

const WEB = process.env.E2E_BASE_URL ?? 'http://localhost:5173';
const API = process.env.E2E_API_URL ?? 'http://localhost:8080/api/v1';
const PASSWORD = 'Demo1234!';
const ADMIN = 'demo.admin@ankarabilim.edu.tr';
const SECRETARY = 'demo.secretary1@ankarabilim.edu.tr';
const ASSISTANT_SCREENS = ['Trainings', 'Lab requests', 'Manage resources'];
const STUDENT_SCREENS = ['My reservations', 'Reserve lab equipment', 'Book appointment'];

async function signIn(page, email) {
  await page.goto(`${WEB}/login`);
  await page.getByLabel('School e-mail').fill(email);
  await page.getByLabel('Password').fill(PASSWORD);
  await page.getByRole('button', { name: 'Sign in' }).click();
  await expect(page.getByRole('button', { name: 'Sign out' })).toBeVisible();
}

const menuItem = (page, name) => page.getByRole('menuitem', { name });

test('E2E-03-01 Admin gives a new user a staff role', async ({ page, request }) => {
  // Given: a new user registered with a school e-mail (role STUDENT).
  const runId = Date.now().toString(36);
  const user = { email: `e2e.role.${runId}@ankarabilim.edu.tr`, fullName: `E2E Role ${runId}`, password: PASSWORD };
  const res = await request.post(`${API}/auth/register`, { data: user });
  expect(res.status(), 'register').toBe(201);
  expect((await res.json()).role).toBe('STUDENT');

  // When: as Admin, open "Users and roles" from the menu, find the user and change the role to RESEARCH_ASSISTANT.
  await signIn(page, ADMIN);
  await expect(page.getByText('(ADMIN)')).toBeVisible();
  await menuItem(page, 'Users and roles').click();
  await expect(page.locator('.ant-card-head-title', { hasText: 'Users and roles' })).toBeVisible();
  await page.getByPlaceholder('Search by name or e-mail').fill(user.email);
  await page.getByRole('button', { name: 'Search' }).click();
  const row = page.locator('.ant-table-tbody tr.ant-table-row').filter({ hasText: user.email });
  await expect(row).toHaveCount(1);
  await expect(row).toContainText('Student');

  await row.getByLabel(`New role for ${user.fullName}`).click();
  await page.locator('.ant-select-dropdown:visible .ant-select-item-option').filter({ hasText: 'Research assistant' }).click();
  await row.getByRole('button', { name: 'Save' }).click();
  await page.locator('.ant-popconfirm:visible').getByRole('button', { name: 'Change' }).click();

  // Then: the user is listed with the new role.
  await expect(page.getByText(`${user.fullName} is now Research assistant.`)).toBeVisible();
  await expect(row.locator('.ant-tag')).toHaveText('Research assistant');

  // And: when that user logs in, the menu shows the research assistant screens and not the student screens.
  await page.getByRole('button', { name: 'Sign out' }).click();
  await signIn(page, user.email);
  await expect(page.getByText('(RESEARCH_ASSISTANT)')).toBeVisible();
  for (const name of ASSISTANT_SCREENS) await expect(menuItem(page, name)).toBeVisible();
  for (const name of STUDENT_SCREENS) await expect(menuItem(page, name)).toHaveCount(0);
});

test('E2E-03-02 Only an admin can assign roles', async ({ page }) => {
  // Given: I am logged in as Secretary.
  await signIn(page, SECRETARY);
  await expect(page.getByText('(SECRETARY)')).toBeVisible();

  // Then: the role management screen is not in my menu, and opening its URL shows the 403 page.
  await expect(menuItem(page, 'Office hour cancellations')).toBeVisible();
  await expect(menuItem(page, 'Users and roles')).toHaveCount(0);
  await page.goto(`${WEB}/admin/users`);
  await expect(page.getByText('You do not have permission to access this page.')).toBeVisible();
  await expect(page.getByText('Users and roles', { exact: true })).toHaveCount(0);
});
