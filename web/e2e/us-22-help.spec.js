// US-22 (#26) Help appointment from a lab reservation – E2E scenarios E2E-22-01 and E2E-22-02
// (docs/test/e2e-scenarios.md), Mürsel.
// Runs against `docker compose up --build` (web :5173, API :8080) with the seeded demo users.
// "Given" data is prepared through the API with unique names per run; every "When" step is done in the browser.
// Needs B6 from the setup project: E2E_RUN_CATEGORY = the device category Student is approved and trained for.
import { expect, test } from '@playwright/test';
/* global process */

const WEB = process.env.E2E_BASE_URL ?? 'http://localhost:5173';
const API = process.env.E2E_API_URL ?? 'http://localhost:8080/api/v1';
const PASSWORD = 'Demo1234!';
const EMAIL = {
  student: 'demo.student1@ankarabilim.edu.tr',
  assistant: 'demo.assistant1@ankarabilim.edu.tr',
};
const CATEGORY = process.env.E2E_RUN_CATEGORY;

// ---- time helpers: Istanbul is UTC+3 all year (no daylight saving) -------------------------------
const IST_MS = 3 * 60 * 60 * 1000;
const DAY_MS = 24 * 60 * 60 * 1000;
const WEEKDAYS = ['SUNDAY', 'MONDAY', 'TUESDAY', 'WEDNESDAY', 'THURSDAY', 'FRIDAY', 'SATURDAY'];
const MONTHS = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'];
const ist = (date) => new Date(date.getTime() + IST_MS); // read with getUTC*()
const pad = (n) => String(n).padStart(2, '0');
const hhmm = (minutes) => `${pad(Math.floor(minutes / 60))}:${pad(minutes % 60)}`;
/** 00:00 Istanbul of the day `days` after today, as a UTC Date. */
const dayStart = (days) => {
  const local = ist(new Date());
  return new Date(Date.UTC(local.getUTCFullYear(), local.getUTCMonth(), local.getUTCDate()) - IST_MS + days * DAY_MS);
};
/** The date picker format of "Today's appointments": "30 Dec 2026". */
const pickerDate = (date) => {
  const d = ist(date);
  return `${pad(d.getUTCDate())} ${MONTHS[d.getUTCMonth()]} ${d.getUTCFullYear()}`;
};

/** "30.12.2026" and "10:20" in Istanbul time, as the screens show them. */
const dotDate = (date) => `${pad(ist(date).getUTCDate())}.${pad(ist(date).getUTCMonth() + 1)}.${ist(date).getUTCFullYear()}`;
const istTime = (date) => `${pad(ist(date).getUTCHours())}:${pad(ist(date).getUTCMinutes())}`;

// ---- API helpers (Given steps) -------------------------------------------------------------------
async function login(request, email) {
  const res = await request.post(`${API}/auth/login`, { data: { email, password: PASSWORD } });
  expect(res.ok(), `login ${email}`).toBeTruthy();
  return (await res.json()).accessToken;
}

async function call(request, token, method, path, data) {
  const res = await request.fetch(`${API}${path}`, { method, data, headers: { Authorization: `Bearer ${token}` } });
  const body = res.status() === 204 ? null : await res.json();
  return { status: res.status(), body };
}

async function ok(request, token, method, path, data) {
  const { status, body } = await call(request, token, method, path, data);
  expect(status, `${method} ${path}: ${JSON.stringify(body)}`).toBeLessThan(300);
  return body;
}

/** The user id (JWT `sub`) of a token. */
const userIdOf = (token) => JSON.parse(atob(token.split('.')[1].replace(/-/g, '+').replace(/_/g, '/'))).sub;

/**
 * A 20-minute weekly hour of a host and its first slot on a date in `freeDates` (Istanbul yyyy-mm-dd, earliest first).
 * The demo accounts are shared by every scenario and run, so the weekday comes from the first free date, and on
 * 409 SCHEDULE_OVERLAP the next 20 minutes, then the next free weekday are tried.
 */
async function weeklyHoursOn(request, token, hours, freeDates) {
  const tried = new Set();
  for (const date of freeDates) {
    const weekday = WEEKDAYS[new Date(`${date}T12:00:00Z`).getUTCDay()];
    if (tried.has(weekday)) continue;
    tried.add(weekday);
    for (let start = 7 * 60; start + 20 <= 21 * 60; start += 20) {
      const { status, body } = await call(request, token, 'POST', '/office-hours', {
        ...hours, dayOfWeek: weekday, startTime: hhmm(start), endTime: hhmm(start + 20), slotMinutes: 20,
      });
      if (status !== 201) {
        expect(body?.code, JSON.stringify(body)).toBe('SCHEDULE_OVERLAP');
        continue;
      }
      const from = encodeURIComponent(dayStart(1).toISOString());
      const to = encodeURIComponent(dayStart(29).toISOString());
      const slots = await ok(request, token, 'GET', `/office-hours/${body.id}/slots?from=${from}&to=${to}`);
      const slot = slots.find((x) => freeDates.includes(istDay(x.startsAt)));
      if (slot) return slot;
    }
  }
  throw new Error('No free time for the weekly hours.');
}

/** Istanbul dates from `first` to 27 days ahead (the help dialog offers four weeks) that are not in `busy`. */
const freeDatesFrom = (first, busy) =>
  Array.from({ length: 28 - first }, (_, i) => ist(dayStart(first + i)).toISOString().slice(0, 10)).filter((d) => !busy.has(d));

const istDay = (iso) => ist(new Date(iso)).toISOString().slice(0, 10);

/** Istanbul dates on which the student already has an approved appointment with the host (daily limit, US-18). */
async function busyDays(request, token, hostId) {
  const mine = await ok(request, token, 'GET', '/appointments/my?status=APPROVED');
  return new Set(mine.filter((a) => a.hostId === hostId).map((a) => istDay(a.startsAt)));
}

async function signIn(page, email) {
  await page.goto(`${WEB}/login`);
  await page.getByLabel('School e-mail').fill(email);
  await page.getByLabel('Password').fill(PASSWORD);
  await page.getByRole('button', { name: 'Sign in' }).click();
}

/** B2 + B7: a device of this run and Student's lab reservation on it tomorrow 10:00–11:00, approved or still PENDING. */
async function labReservation(request, run, approve) {
  const [student, assistant] = await Promise.all([EMAIL.student, EMAIL.assistant].map((e) => login(request, e)));
  const deviceName = `E2E Scope ${run}`;
  const device = await ok(request, assistant, 'POST', '/resources', {
    name: deviceName, type: 'DEVICE', category: CATEGORY, location: `Lab E2E-${run}`,
  });
  const startsAt = new Date(dayStart(1).getTime() + 10 * 60 * 60 * 1000);
  const purpose = `E2E ${run} measurements`;
  const reservation = await ok(request, student, 'POST', '/reservations', {
    resourceId: device.id, startsAt: startsAt.toISOString(),
    endsAt: new Date(startsAt.getTime() + 60 * 60 * 1000).toISOString(), purpose,
  });
  if (approve) await ok(request, assistant, 'POST', `/reservations/${reservation.id}/approve`);
  return { student, assistant, deviceName, purpose, when: `${dotDate(startsAt)} 10:00–11:00` };
}

test.use({ timezoneId: 'Europe/Istanbul' });
test.skip(!CATEGORY, 'Needs the setup project (E2E_RUN_CATEGORY, B6).');

test('E2E-22-01 – Student asks for help with an approved reservation', async ({ page, browser, request }) => {
  const run = Date.now().toString(36).toUpperCase();
  const g = await labReservation(request, run, true);
  // B5: support hours of Assistant on a day where Student has no appointment with Assistant yet (daily limit, US-18).
  const location = `Support E2E-${run}`;
  const slot = await weeklyHoursOn(request, g.assistant, { type: 'SUPPORT', location },
    freeDatesFrom(2, await busyDays(request, g.student, userIdOf(g.assistant))));
  const slotStart = new Date(slot.startsAt);
  const topic = `E2E ${run}: the probe shows no signal`;

  // When: open the reservation, choose "Get help", pick the support slot and enter a topic.
  await signIn(page, EMAIL.student);
  await page.getByRole('menuitem', { name: 'My reservations' }).click();
  await page.locator('.ant-table-tbody tr').filter({ hasText: g.purpose }).getByRole('button', { name: 'Get help' }).click();
  const dialog = page.getByRole('dialog', { name: 'Get help from an assistant' });
  await expect(dialog).toContainText(g.deviceName);
  await dialog.getByLabel('Support hours').click();
  await dialog.getByLabel('Support hours').fill(location);
  await page.locator('.ant-select-item-option').filter({ hasText: location }).click();
  await dialog.getByLabel('Free slot').click();
  await page.locator('.ant-select-item-option').filter({ hasText: `${dotDate(slotStart)} ${istTime(slotStart)}` }).click();
  await dialog.getByLabel('Topic').fill(topic);
  await dialog.getByRole('button', { name: 'Book help appointment' }).click();

  // Then: a support appointment is APPROVED and shows the device and the time of the reservation.
  const mine = page.locator('.ant-table-tbody tr').filter({ hasText: topic });
  await expect(mine).toContainText('APPROVED');
  await expect(mine).toContainText(g.deviceName);
  await expect(mine).toContainText(g.when);

  // And: Assistant sees the same device and time in "Today's appointments".
  const assistantPage = await browser.newPage({ timezoneId: 'Europe/Istanbul' });
  await signIn(assistantPage, EMAIL.assistant);
  await assistantPage.getByRole('menuitem', { name: "Today's appointments" }).click();
  const picker = assistantPage.getByPlaceholder('Select date');
  await picker.click();
  await picker.fill(pickerDate(slotStart));
  await picker.press('Enter');
  const incoming = assistantPage.locator('.ant-table-tbody tr').filter({ hasText: topic });
  await expect(incoming).toContainText(g.deviceName);
  await expect(incoming).toContainText(g.when);
  await assistantPage.close();
});

test('E2E-22-02 – Only for my own approved or checked-in reservation', async ({ page, request }) => {
  const run = Date.now().toString(36).toUpperCase();
  const g = await labReservation(request, run, false);

  await signIn(page, EMAIL.student);
  await page.getByRole('menuitem', { name: 'My reservations' }).click();
  const row = page.locator('.ant-table-tbody tr').filter({ hasText: g.purpose });
  await expect(row).toContainText('PENDING');
  await expect(row.getByRole('button', { name: 'Get help' })).toHaveCount(0);
});
