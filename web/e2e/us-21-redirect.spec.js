// US-21 (#25) Redirect an appointment – E2E scenarios E2E-21-01 and E2E-21-02 (docs/test/e2e-scenarios.md), Emir.
// Runs against `docker compose up --build` (web :5173, API :8080) with the seeded demo users.
// "Given" data is prepared through the API with unique names per run; every "When" step is done in the browser.
import { expect, test } from '@playwright/test';
/* global process */

const WEB = process.env.E2E_BASE_URL ?? 'http://localhost:5173';
const API = process.env.E2E_API_URL ?? 'http://localhost:8080/api/v1';
const PASSWORD = 'Demo1234!';
const EMAIL = {
  student: 'demo.student1@ankarabilim.edu.tr',
  student2: 'demo.student2@ankarabilim.edu.tr',
  instructor: 'demo.instructor1@ankarabilim.edu.tr',
  assistant: 'demo.assistant1@ankarabilim.edu.tr',
};
const NO_SLOT_MESSAGE = 'There is no free slot left in the selected support hour.';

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

/** Istanbul dates from `first` to 27 days ahead (the redirect dialog offers four weeks) that are not in `busy`. */
const freeDatesFrom = (first, busy) =>
  Array.from({ length: 28 - first }, (_, i) => ist(dayStart(first + i)).toISOString().slice(0, 10)).filter((d) => !busy.has(d));

const book = (request, token, slotId, topic) => ok(request, token, 'POST', '/appointments', { slotId, topic });
const istDay = (iso) => ist(new Date(iso)).toISOString().slice(0, 10);

/** Istanbul dates on which the student already has an approved appointment with the host (daily limit, US-18). */
async function busyDays(request, token, hostId) {
  const mine = await ok(request, token, 'GET', '/appointments/my?status=APPROVED');
  return new Set(mine.filter((a) => a.hostId === hostId).map((a) => istDay(a.startsAt)));
}

/**
 * Office hours of Instructor with Student's appointment, and support hours of Assistant with a free slot on a day
 * where neither Student nor Student 2 has an appointment with Assistant yet. The demo accounts are shared by every
 * scenario and run, so days that are already used are skipped.
 */
async function arrange(request, run) {
  const [student, student2, instructor, assistant] = await Promise.all(
    [EMAIL.student, EMAIL.student2, EMAIL.instructor, EMAIL.assistant].map((e) => login(request, e)),
  );
  const topic = `E2E ${run}: I need help with the oscilloscope probe`;
  const location = `Lab E2E-${run}`;

  // Office hours of Instructor on a day where Student has no appointment with Instructor yet (daily limit, US-18).
  const officeSlot = await weeklyHoursOn(request, instructor, { type: 'OFFICE_HOUR', location: `Room E2E-${run}` },
    freeDatesFrom(2, await busyDays(request, student, userIdOf(instructor))));
  const appointment = await book(request, student, officeSlot.id, topic);

  // Support hours of Assistant on a day where neither Student nor Student 2 has an appointment with Assistant yet.
  const assistantId = userIdOf(assistant);
  const busy = new Set([...(await busyDays(request, student, assistantId)), ...(await busyDays(request, student2, assistantId))]);
  const slot = await weeklyHoursOn(request, assistant, { type: 'SUPPORT', location }, freeDatesFrom(2, busy));

  return { student, student2, officeDay: new Date(appointment.startsAt), topic, location, appointment, support: { slot } };
}

async function signIn(page, email) {
  await page.goto(`${WEB}/login`);
  await page.getByLabel('School e-mail').fill(email);
  await page.getByLabel('Password').fill(PASSWORD);
  await page.getByRole('button', { name: 'Sign in' }).click();
}

/** As Instructor: open "Today's appointments" from the menu, go to the day, open the dialog on Student's appointment. */
async function openRedirectDialog(page, g) {
  await signIn(page, EMAIL.instructor);
  await page.getByRole('menuitem', { name: "Today's appointments" }).click();
  const picker = page.getByPlaceholder('Select date');
  await picker.click();
  await picker.fill(pickerDate(g.officeDay));
  await picker.press('Enter');

  const row = page.locator('.ant-table-tbody tr').filter({ hasText: g.topic });
  await expect(row).toHaveCount(1);
  await expect(row).toContainText('APPROVED');
  await row.getByRole('button', { name: 'Redirect to assistant' }).click();

  const dialog = page.getByRole('dialog', { name: 'Redirect to assistant' });
  await dialog.getByLabel('Support hours').click();
  await dialog.getByLabel('Support hours').fill(g.location); // the list can be long: search by the unique location
  await page.locator('.ant-select-item-option').filter({ hasText: g.location }).click();
  const slotTime = ist(new Date(g.support.slot.startsAt));
  const slotText = `${pad(slotTime.getUTCDate())}.${pad(slotTime.getUTCMonth() + 1)}.${slotTime.getUTCFullYear()} ${hhmm(slotTime.getUTCHours() * 60 + slotTime.getUTCMinutes())}`;
  await dialog.getByLabel('Free slot').click();
  await page.locator('.ant-select-item-option').filter({ hasText: slotText }).click();
  return { dialog, row };
}

test.use({ timezoneId: 'Europe/Istanbul' });

test('E2E-21-01 – Instructor redirects to a support hour', async ({ page, browser, request }) => {
  const run = Date.now().toString(36).toUpperCase();
  const g = await arrange(request, run);

  // When: as Instructor, choose "Redirect to assistant" and pick the free support slot.
  const { dialog } = await openRedirectDialog(page, g);
  await dialog.getByRole('button', { name: 'Redirect' }).click();
  await expect(page.getByText('The appointment was redirected. The student has been notified.')).toBeVisible();

  // Then: the old appointment is shown as CANCELLED.
  const cancelledCard = page.locator('.ant-card').filter({ hasText: 'Cancelled (' });
  await expect(cancelledCard.locator('.ant-table-tbody tr').filter({ hasText: g.topic })).toContainText('CANCELLED');

  // And: as Student, the new support appointment with the same topic is APPROVED, and the notification is there.
  const studentPage = await browser.newPage({ timezoneId: 'Europe/Istanbul' });
  await signIn(studentPage, EMAIL.student);
  await studentPage.getByRole('menuitem', { name: 'My reservations' }).click();
  const mine = studentPage.locator('.ant-table-tbody tr').filter({ hasText: g.topic });
  await expect(mine).toHaveCount(1); // "Upcoming" hides the cancelled one
  await expect(mine).toContainText('APPROVED');
  await studentPage.getByRole('menuitem', { name: 'Notifications' }).click();
  await expect(studentPage.getByText(/redirected to a research assistant's support hour/).first()).toBeVisible();
  await studentPage.close();
});

test('E2E-21-02 – No free slot', async ({ page, request }) => {
  const run = Date.now().toString(36).toUpperCase();
  const g = await arrange(request, run);

  const { dialog, row } = await openRedirectDialog(page, g);

  // Given: the support slot Instructor picked is booked by someone else in the meantime.
  await book(request, g.student2, g.support.slot.id, `E2E ${run}: someone else was faster`);

  // When: Instructor confirms the redirect.
  await dialog.getByRole('button', { name: 'Redirect' }).click();

  // Then: the no-available-slot message is shown and the original appointment stays APPROVED.
  await expect(dialog.getByText(NO_SLOT_MESSAGE)).toBeVisible();
  await dialog.getByRole('button', { name: 'Close', exact: true }).last().click();
  await expect(row).toContainText('APPROVED');
  const { body } = await call(request, g.student, 'GET', `/reservations/${g.appointment.id}`);
  expect(body.status).toBe('APPROVED');
});
