// Browser helpers for the "When" and "Then" steps.
import { expect } from '@playwright/test';
import { PASSWORD } from './api.js';

/** B1: logs in through the login page in a browser context of its own and returns its page. */
export async function signIn(browser, user) {
  const page = await browser.newPage();
  await page.goto('/login');
  await page.getByLabel('School e-mail').fill(user.email);
  await page.getByLabel('Password').fill(PASSWORD);
  await page.getByRole('button', { name: 'Sign in' }).click();
  await expect(page.getByText(`${user.name} (${user.role})`)).toBeVisible();
  return page;
}

/** Opens a screen from the menu (Definition of Done). Not exact: the name of a menu item includes its icon. */
export async function openMenu(page, name) {
  await page.getByRole('menuitem', { name }).click();
  await expect(page.getByRole('heading', { name, exact: true })).toBeVisible();
}

export const card = (page, title) =>
  page.locator('.ant-card').filter({ has: page.locator('.ant-card-head-title', { hasText: title }) });

/** The rows of a table that contain every one of the texts. */
export const rows = (scope, ...texts) =>
  texts.reduce((found, hasText) => found.filter({ hasText }), scope.locator('.ant-table-tbody tr.ant-table-row'));

/** Types a value into a date or time picker and confirms it. */
export async function pick(input, value) {
  await input.click();
  await input.fill(value);
  await input.press('Enter');
}

/** Chooses the option with this text. A long list renders only the visible options, so it is scrolled until it is there. */
export async function choose(page, select, text) {
  await select.click();
  const list = page.locator('.ant-select-dropdown:visible');
  const option = list.locator('.ant-select-item-option').filter({ hasText: text });
  await expect(list).toBeVisible();
  await expect(async () => {
    if ((await option.count()) === 0) {
      await list.hover();
      await page.mouse.wheel(0, 150);
    }
    await expect(option).toHaveCount(1, { timeout: 200 });
  }).toPass();
  await option.click();
    // The closing list stays visible during its animation; the next choose() must not find two open lists.
  await expect(list).toHaveCount(0);
}
