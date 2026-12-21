// US-10 (#14) Weekly calendar – E2E scenario E2E-10-01 (docs/test/e2e-scenarios.md), Emir.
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

// ---- time helpers: Istanbul is UTC+3 all year (no daylight saving) -------------------------------
const IST_MS = 3 * 60 * 60 * 1000;
const DAY_MS = 24 * 60 * 60 * 1000;
const WEEKDAYS = ['SUNDAY', 'MONDAY', 'TUESDAY', 'WEDNESDAY', 'THURSDAY', 'FRIDAY', 'SATURDAY'];
const ist = (date) => new Date(date.getTime() + IST_MS); // read with getUTC*()
const pad = (n) => String(n).padStart(2, '0');
const hhmm = (minutes) => `${pad(Math.floor(minutes / 60))}:${pad(minutes % 60)}`;
/** Monday 00:00 Istanbul of the week that contains `date`, as a UTC Date. */
const mondayOf = (date) => {
  const local = ist(date);
  const midnight = Date.UTC(local.getUTCFullYear(), local.getUTCMonth(), local.getUTCDate()) - IST_MS;
  return new Date(midnight - ((local.getUTCDay() + 6) % 7) * DAY_MS);
};
const isoDate = (date) => ist(date).toISOString().slice(0, 10);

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

/** Weekly hours; on 409 SCHEDULE_OVERLAP (hours left by an earlier run) the next free hour of the day is tried. */
async function weeklyHours(request, token, hours, startMinutes, tries = 1) {
  for (let i = 0; i < tries; i++) {
    const start = startMinutes + i * 60;
    const { status, body } = await call(request, token, 'POST', '/office-hours', {
      ...hours,
      startTime: hhmm(start),
      endTime: hhmm(start + 40),
      slotMinutes: 20,
    });
    if (status === 201) return body;
    expect(body?.code, JSON.stringify(body)).toBe('SCHEDULE_OVERLAP');
  }
  throw new Error('No free time for the weekly hours.');
}

async function slotAt(request, token, scheduleId, startsAt) {
  const from = encodeURIComponent(new Date(startsAt.getTime() - 60_000).toISOString());
  const to = encodeURIComponent(new Date(startsAt.getTime() + DAY_MS).toISOString());
  const slots = await ok(request, token, 'GET', `/office-hours/${scheduleId}/slots?from=${from}&to=${to}`);
  const slot = slots.find((s) => new Date(s.startsAt).getTime() === startsAt.getTime());
  expect(slot, `slot at ${startsAt.toISOString()}`).toBeTruthy();
  return slot;
}

const book = (request, token, slotId) =>
  ok(request, token, 'POST', '/appointments', { slotId, topic: 'I need an oscilloscope for my project' });

/** The user id (JWT `sub`) of a token. */
const userIdOf = (token) => JSON.parse(atob(token.split('.')[1].replace(/-/g, '+').replace(/_/g, '/'))).sub;

/**
 * Istanbul dates (yyyy-mm-dd) on which the student already has an approved appointment with the host. The demo
 * accounts are shared by every scenario and run, and the daily limit (US-18) allows only one such appointment a day.
 */
async function busyDays(request, token, hostId) {
  const mine = await ok(request, token, 'GET', '/appointments/my?status=APPROVED');
  return new Set(mine.filter((a) => a.hostId === hostId).map((a) => isoDate(new Date(a.startsAt))));
}

// ---- scenario ------------------------------------------------------------------------------------
test.use({ timezoneId: 'Europe/Istanbul' });

test('E2E-10-01 – All my bookings in one list', async ({ page, request }) => {
  test.setTimeout(240_000); // the training must have started before it can be recorded (US-14)

  const run = Date.now().toString(36).toUpperCase();
  const category = `E2E-Scope-${run}`;
  const room = `Room E2E-${run}`;
  const lab = `Lab E2E-${run}`;

  const now = new Date();
  // Training today at the next full minute (+1 when the minute is almost over), so it can be booked and then recorded.
  const nowIst = ist(now);
  const trainingStartMin = nowIst.getUTCHours() * 60 + nowIst.getUTCMinutes() + (nowIst.getUTCSeconds() < 40 ? 1 : 2);
  test.skip(trainingStartMin + 40 >= 24 * 60, 'Training hours cannot cross midnight; run again after 00:00.');

  const [student, student2, instructor, assistant] = await Promise.all(
    [EMAIL.student, EMAIL.student2, EMAIL.instructor, EMAIL.assistant].map((e) => login(request, e)),
  );
  const instructorBusy = new Set([
    ...(await busyDays(request, student, userIdOf(instructor))),
    ...(await busyDays(request, student2, userIdOf(instructor))),
  ]);
  const assistantBusy = await busyDays(request, student, userIdOf(assistant));
  expect(assistantBusy.has(isoDate(now)), 'Student already has an appointment with Assistant today (daily limit)').toBeFalsy();

  // The week the student selects: the first of the next three weeks in which today's weekday is free with Assistant
  // (for the second training slot) and some day is free with Instructor for both students.
  const thisMonday = mondayOf(now);
  let weeksAhead;
  let officeDay;
  for (let k = 1; k <= 3 && !officeDay; k++) {
    if (assistantBusy.has(isoDate(new Date(now.getTime() + 7 * k * DAY_MS)))) continue;
    const monday = new Date(thisMonday.getTime() + 7 * k * DAY_MS);
    officeDay = [0, 1, 2, 3, 4, 5, 6].map((d) => new Date(monday.getTime() + d * DAY_MS)).find((d) => !instructorBusy.has(isoDate(d)));
    weeksAhead = k;
  }
  expect(officeDay, 'a free week in the next three weeks').toBeTruthy();
  const selectedWeek = new Date(thisMonday.getTime() + 7 * weeksAhead * DAY_MS);
  const friday10 = new Date(selectedWeek.getTime() + 4 * DAY_MS + 10 * 60 * 60 * 1000);

  // B2: a device of a new category.
  const device = await ok(request, assistant, 'POST', '/resources', {
    name: `E2E Oscilloscope ${run}`, type: 'DEVICE', category, location: lab,
  });

  // B3: Instructor's office hours on that day; Student books one slot, Student 2 the next one.
  const officeHours = await weeklyHours(request, instructor,
    { type: 'OFFICE_HOUR', dayOfWeek: WEEKDAYS[ist(officeDay).getUTCDay()], location: room }, 7 * 60, 13);
  const [h, m] = officeHours.startTime.split(':').map(Number);
  const officeStart = new Date(officeDay.getTime() + (h * 60 + m) * 60_000);
  const officeSlot = await slotAt(request, student, officeHours.id, officeStart);
  const officeAppointment = await book(request, student, officeSlot.id);
  const otherSlot = await slotAt(request, student2, officeHours.id, new Date(officeStart.getTime() + 20 * 60_000));
  await book(request, student2, otherSlot.id);

  // B4 + B6: training hours today at the next minute; Student books today's slot and next week's slot.
  const training = await weeklyHours(request, assistant, {
    type: 'TRAINING', dayOfWeek: WEEKDAYS[nowIst.getUTCDay()], location: lab, deviceCategory: category,
  }, trainingStartMin);
  const todayStart = new Date(mondayOf(now).getTime() + ((nowIst.getUTCDay() + 6) % 7) * DAY_MS + trainingStartMin * 60_000);
  const todayTraining = await book(request, student, (await slotAt(request, student, training.id, todayStart)).id);
  const nextWeekTraining = await book(request, student,
    (await slotAt(request, student, training.id, new Date(todayStart.getTime() + 7 * weeksAhead * DAY_MS))).id);

  await ok(request, instructor, 'POST', '/lab-approvals', {
    appointmentId: officeAppointment.id, deviceCategory: category, expiresOn: isoDate(new Date(selectedWeek.getTime() + 30 * DAY_MS)),
  });
  await page.waitForTimeout(Math.max(0, todayStart.getTime() - Date.now()) + 2_000);
  await ok(request, assistant, 'POST', '/training-authorizations', { appointmentId: todayTraining.id });

  // B7 (without the approval): a lab reservation on Friday of the selected week, still PENDING.
  const reservation = await ok(request, student, 'POST', '/reservations', {
    resourceId: device.id, startsAt: friday10.toISOString(),
    endsAt: new Date(friday10.getTime() + 60 * 60_000).toISOString(), purpose: 'E2E test',
  });

  // ---- When: as Student, open the calendar from the menu and select that week ----
  await page.goto(`${WEB}/login`);
  await page.getByLabel('School e-mail').fill(EMAIL.student);
  await page.getByLabel('Password').fill(PASSWORD);
  await page.getByRole('button', { name: 'Sign in' }).click();
  await page.getByRole('menuitem', { name: 'My calendar' }).click();
  await expect(page.getByRole('heading', { name: 'My calendar' })).toBeVisible();

  const weekLoaded = page.waitForResponse(
    (r) => r.url().includes('/me/calendar') && r.url().includes(encodeURIComponent(selectedWeek.toISOString())),
  );
  for (let k = 0; k < weeksAhead; k++) await page.getByRole('button', { name: 'Next week' }).click();
  await weekLoaded;

  // ---- Then: my three bookings of this run, in time order, with type label and status ----
  const expected = [
    { at: officeStart, type: 'Appointment', title: `Office hour – ${room}`, status: 'APPROVED' },
    { at: new Date(nextWeekTraining.startsAt), type: 'Training', title: `${category} training – ${lab}`, status: 'APPROVED' },
    { at: friday10, type: 'Lab reservation', title: `E2E Oscilloscope ${run} – ${lab}`, status: reservation.status },
  ].sort((a, b) => a.at - b.at);

  // Student 2's appointment has the same title, so exactly three rows of this run also proves it is not shown.
  const rows = page.locator('.ant-table-tbody tr').filter({ hasText: run });
  await expect(rows).toHaveCount(3);
  for (const [i, e] of expected.entries()) {
    const row = rows.nth(i);
    await expect(row).toContainText(e.title);
    await expect(row.getByText(e.type, { exact: true })).toBeVisible();
    await expect(row).toContainText(e.status);
    await expect(row).toContainText(hhmm(ist(e.at).getUTCHours() * 60 + ist(e.at).getUTCMinutes()));
  }
});
