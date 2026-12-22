// US-10 (#14) Weekly calendar – E2E scenario E2E-10-01 (docs/test/e2e-scenarios.md), Emir.
// Runs against `docker compose up --build` (web :5173, API :8080) with the seeded demo users.
// "Given" data is prepared through the API with unique names per run; every "When" step is done in the browser.
// B6 (Student eligible for a device category) comes from the setup project: it sets E2E_RUN_CATEGORY to the run
// category. Without it (running this file alone) the test prepares B6 itself with a training slot today.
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
async function weeklyHours(request, token, hours, startMinutes, tries = 1, minutes = 40) {
  for (let i = 0; i < tries; i++) {
    const start = startMinutes + i * 60;
    const { status, body } = await call(request, token, 'POST', '/office-hours', {
      ...hours,
      startTime: hhmm(start),
      endTime: hhmm(start + minutes),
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

/** A free 20-minute slot on the given Istanbul day: weekly hours on its weekday, trying the next 20 minutes on 409 SCHEDULE_OVERLAP. */
async function slotOn(request, token, hours, day) {
  const schedule = await weeklyHours(request, token, { ...hours, dayOfWeek: WEEKDAYS[ist(day).getUTCDay()] }, 7 * 60, 13);
  const [h, m] = schedule.startTime.split(':').map(Number);
  return { schedule, slot: await slotAt(request, token, schedule.id, new Date(day.getTime() + (h * 60 + m) * 60_000)) };
}

/**
 * Fallback B4 + B6 when no setup project ran (E2E_RUN_CATEGORY not set): makes Student eligible for `category`.
 * Training hours today start at the next full minute, or at the end of the Assistant's last hours today if that is
 * later (same rule as the setup project), so this never overlaps hours of an earlier run.
 */
async function makeEligible(request, page, { student, instructor, assistant, category, location, officeAppointment, expiresOn }) {
  const now = new Date();
  const nowIst = ist(now);
  const today = WEEKDAYS[nowIst.getUTCDay()];
  expect((await busyDays(request, student, userIdOf(assistant))).has(isoDate(now)),
    'Student already has an appointment with Assistant today (daily limit): run with the setup project').toBeFalsy();

  const hours = await ok(request, assistant, 'GET', `/office-hours?hostId=${userIdOf(assistant)}`);
  const toMin = (t) => Number(t.slice(0, 2)) * 60 + Number(t.slice(3, 5));
  const lastEnd = Math.max(0, ...hours.filter((x) => x.active && x.dayOfWeek === today).map((x) => toMin(x.endTime)));
  const start = Math.max(nowIst.getUTCHours() * 60 + nowIst.getUTCMinutes() + (nowIst.getUTCSeconds() < 40 ? 1 : 2), lastEnd);
  test.skip(start + 20 > 24 * 60, 'Training hours cannot cross midnight; run again after 00:00.');
  test.skip(start * 60_000 - (nowIst.getUTCHours() * 60 + nowIst.getUTCMinutes()) * 60_000 > 5 * 60_000,
    "The Assistant has hours later today, so the fallback would wait too long: run with the setup project (E2E_RUN_CATEGORY).");

  const training = await weeklyHours(request, assistant,
    { type: 'TRAINING', dayOfWeek: today, location, deviceCategory: category }, start, 1, 20);
  const startsAt = new Date(mondayOf(now).getTime() + ((nowIst.getUTCDay() + 6) % 7) * DAY_MS + start * 60_000);
  const appointment = await book(request, student, (await slotAt(request, student, training.id, startsAt)).id);
  await ok(request, instructor, 'POST', '/lab-approvals', { appointmentId: officeAppointment.id, deviceCategory: category, expiresOn });
  await page.waitForTimeout(Math.max(0, startsAt.getTime() - Date.now()) + 2_000);
  await ok(request, assistant, 'POST', '/training-authorizations', { appointmentId: appointment.id });
}

// ---- scenario ------------------------------------------------------------------------------------
test.use({ timezoneId: 'Europe/Istanbul' });

test('E2E-10-01 – All my bookings in one list', async ({ page, request }) => {
  test.setTimeout(240_000); // without the setup project the fallback waits until its training has started (US-14)

  const run = Date.now().toString(36).toUpperCase();
  // The run category of the setup project (B6: Student has approval and training for it), else our own.
  const runCategory = process.env.E2E_RUN_CATEGORY;
  const category = runCategory ?? `E2E-Scope-${run}`;
  const room = `Room E2E-${run}`;
  const lab = `Lab E2E-${run}`;

  const [student, student2, instructor, assistant] = await Promise.all(
    [EMAIL.student, EMAIL.student2, EMAIL.instructor, EMAIL.assistant].map((e) => login(request, e)),
  );
  // One approved appointment per student, host and day (US-18): skip the days the shared demo accounts already use.
  const instructorBusy = new Set([
    ...(await busyDays(request, student, userIdOf(instructor))),
    ...(await busyDays(request, student2, userIdOf(instructor))),
  ]);
  const assistantBusy = await busyDays(request, student, userIdOf(assistant));

  // The week the student selects: the first of the next three weeks with a day that is free with Instructor for both
  // students and a day that is free with Assistant for Student. Never today, so the setup project's hours are not touched.
  const now = new Date();
  const thisMonday = mondayOf(now);
  let weeksAhead;
  let officeDay;
  let trainingDay;
  for (let k = 1; k <= 3 && !(officeDay && trainingDay); k++) {
    const days = [0, 1, 2, 3, 4, 5, 6].map((d) => new Date(thisMonday.getTime() + (7 * k + d) * DAY_MS));
    officeDay = days.find((d) => !instructorBusy.has(isoDate(d)));
    // Another day than the office hour if possible, so the expected order does not depend on ids.
    const freeForTraining = days.filter((d) => !assistantBusy.has(isoDate(d)));
    trainingDay = freeForTraining.find((d) => isoDate(d) !== isoDate(officeDay ?? d)) ?? freeForTraining[0];
    weeksAhead = k;
  }
  expect(officeDay && trainingDay, 'a free week in the next three weeks').toBeTruthy();
  const selectedWeek = new Date(thisMonday.getTime() + 7 * weeksAhead * DAY_MS);
  const friday10 = new Date(selectedWeek.getTime() + 4 * DAY_MS + 10 * 60 * 60 * 1000);

  // B2: our own device in the category.
  const device = await ok(request, assistant, 'POST', '/resources', {
    name: `E2E Oscilloscope ${run}`, type: 'DEVICE', category, location: lab,
  });

  // B3: Instructor's office hours on the office day; Student books one slot, Student 2 the next one.
  const office = await slotOn(request, instructor, { type: 'OFFICE_HOUR', location: room }, officeDay);
  const officeAppointment = await book(request, student, office.slot.id);
  const otherSlot = await slotAt(request, student2, office.schedule.id, new Date(new Date(office.slot.startsAt).getTime() + 20 * 60_000));
  await book(request, student2, otherSlot.id);

  // B6: from the setup project, or the fallback.
  if (!runCategory)
    await makeEligible(request, page, {
      student, instructor, assistant, category, location: lab, officeAppointment,
      expiresOn: isoDate(new Date(selectedWeek.getTime() + 30 * DAY_MS)),
    });

  // The training of the calendar: our own training hours on the training day of the selected week.
  const training = await slotOn(request, assistant, { type: 'TRAINING', location: lab, deviceCategory: category }, trainingDay);
  const trainingAppointment = await book(request, student, training.slot.id);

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
    { id: officeAppointment.id, at: new Date(office.slot.startsAt), type: 'Appointment', title: `Office hour – ${room}`, status: 'APPROVED' },
    { id: trainingAppointment.id, at: new Date(trainingAppointment.startsAt), type: 'Training', title: `${category} training – ${lab}`, status: 'APPROVED' },
    { id: reservation.id, at: friday10, type: 'Lab reservation', title: `E2E Oscilloscope ${run} – ${lab}`, status: reservation.status },
  ].sort((a, b) => a.at - b.at || a.id.localeCompare(b.id)); // the API orders by start, then by id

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
