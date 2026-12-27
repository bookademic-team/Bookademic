// E2E-MVP-01 (docs/test/e2e-scenarios.md, §3) – the MVP demo journey, and the setup project of every run (#139), Mirac.
// It makes Student eligible for the run category E2E_RUN_CATEGORY (B4 + B6), which playwright.config.js sets.
// Every spec depends on this project and creates its own device in that category.
import { expect, test } from '@playwright/test';
import { apiAs, busyDates, freeTime, hoursOf, USERS } from './support/api.js';
import {
  dayStart, hhmm, isoDate, labDateTime, MINUTE_MS, minutesOf, pickerDate, toMinutes, weekdayOf,
} from './support/time.js';
import { card, choose, openMenu, pick, rows, signIn } from './support/ui.js';
/* global process */

const SLOT = 20;

/**
 * B4: the Assistant's training hours for today, from the next full minute, or from the end of the Assistant's last
 * hours today if that is later (a rerun on the same database). Student books the slot. Returns the appointment.
 */
async function bookNearTraining(assistant, student, category, location) {
  const today = weekdayOf(dayStart());
  expect((await busyDates(student, assistant.id)).has(isoDate(dayStart())),
    'Student already has an open appointment with Assistant today, probably from a run that failed (daily limit). '
    + 'Start from a new database: docker compose down -v').toBeFalsy();

  const ends = (await hoursOf(assistant, assistant.id)).filter((h) => h.dayOfWeek === today).map((h) => toMinutes(h.endTime));
  // At least 20 seconds to create the hours and book the slot before it starts.
  const next = minutesOf(Date.now() + 20_000) + 1;
  const start = Math.max(next, ...ends);
  expect(start + SLOT, 'Training hours cannot cross midnight: run again after 00:00 (Istanbul)').toBeLessThan(24 * 60);

  const hours = await assistant.post('/office-hours', {
    type: 'TRAINING', dayOfWeek: today, startTime: hhmm(start), endTime: hhmm(start + SLOT), slotMinutes: SLOT,
    location, deviceCategory: category,
  });
  const range = [dayStart(), dayStart(1)].map((d) => encodeURIComponent(d.toISOString()));
  const [slot] = await assistant.get(`/office-hours/${hours.id}/slots?from=${range[0]}&to=${range[1]}`);
  return student.post('/appointments', { slotId: slot.id, topic: `E2E training for ${category}` });
}

/** Opens the "Add weekly hour" panel of *My office hours*, fills it and saves it. */
async function addWeeklyHours(page, { type, day, start, end, location, category }) {
  await page.getByRole('button', { name: 'Add weekly hour' }).click();
  const panel = page.getByRole('dialog', { name: 'Add weekly hour' });
  const option = (name) => panel.locator('.ant-segmented-item').filter({ hasText: name });
  const weekday = weekdayOf(day);
  if (type) await option(type).click();
  await option(weekday[0] + weekday.slice(1, 3).toLowerCase()).click();
  await pick(panel.getByLabel('Start'), hhmm(start));
  await pick(panel.getByLabel('End'), hhmm(end));
  await panel.getByLabel('Location').fill(location);
  if (category) await panel.getByLabel('Device category').fill(category);
  await panel.getByRole('button', { name: 'Save' }).click();
  await expect(panel).toBeHidden();
}

/** The weekly hours in the week view on the weekday of `day` that contain every one of the texts. */
const weekHours = (page, day, ...texts) => {
  const weekday = weekdayOf(day);
  const column = page.getByRole('region', { name: weekday[0] + weekday.slice(1).toLowerCase() });
  return texts.reduce((found, hasText) => found.filter({ hasText }), column.locator('.oh-block'));
};

test('E2E-MVP-01 – From office hour to an approved lab reservation', async ({ browser, request }) => {
  const category = process.env.E2E_RUN_CATEGORY;
  expect(category, 'E2E_RUN_CATEGORY is set by playwright.config.js').toBeTruthy();
  const run = category.replace('E2E-Scope-', '');
  const room = `Room E2E-${run}`;
  const lab = `Lab E2E-${run}`;
  const device = `E2E Oscilloscope ${run}-MVP`;
  const topic = `I need an oscilloscope for my project (${run})`;

  const [studentApi, instructorApi, assistantApi] = await Promise.all(
    [USERS.student, USERS.instructor, USERS.assistant].map((u) => apiAs(request, u)),
  );

  // Given: a device of the run category (B2), and Student has booked the near training slot (B4).
  await assistantApi.post('/resources', { name: device, type: 'DEVICE', category, location: lab });
  const training = await bookNearTraining(assistantApi, studentApi, category, lab);
  const trainingStart = new Date(training.startsAt);
  test.setTimeout(Math.max(0, trainingStart - Date.now()) + 3 * MINUTE_MS);

  const instructor = await signIn(browser, USERS.instructor);
  const assistant = await signIn(browser, USERS.assistant);
  const student = await signIn(browser, USERS.student);
  const office = await freeTime(instructorApi, instructorApi.id, 2 * SLOT, await busyDates(studentApi, instructorApi.id));

  await test.step('1 (US-17): Instructor adds weekly office hours', async () => {
    await openMenu(instructor, 'My office hours');
    await addWeeklyHours(instructor, { day: office.day, start: office.start, end: office.start + 2 * SLOT, location: room });
    await expect(instructor.getByText('Office hour saved. 2 slots per week were generated.')).toBeVisible();
    await expect(weekHours(instructor, office.day, room)).toHaveCount(1);
  });

  await test.step('1b (US-17): Assistant adds weekly training hours on a future weekday', async () => {
    const { day, start } = await freeTime(assistantApi, assistantApi.id, 2 * SLOT);
    const time = `${hhmm(start)}–${hhmm(start + 2 * SLOT)}`;
    await openMenu(assistant, 'My office hours');
    await addWeeklyHours(assistant, { type: 'Training hour', day, start, end: start + 2 * SLOT, location: lab, category });
    await expect(assistant.getByText('Training hour saved. 2 slots per week were generated.')).toBeVisible();
    await expect(weekHours(assistant, day, category, time)).toHaveCount(1);
  });

  await test.step('2 (US-18): Student books an office-hour appointment', async () => {
    await openMenu(student, 'Book appointment');
    const form = card(student, 'New appointment');
    await choose(student, form.getByRole('combobox'), room);
    await pick(form.getByPlaceholder('Select date'), pickerDate(office.day));
    await form.getByText(`${hhmm(office.start)}–${hhmm(office.start + SLOT)}`, { exact: true }).click();
    await form.getByLabel('Topic').fill(topic);
    await form.getByRole('button', { name: 'Book appointment' }).click();
    await expect(student.getByText('Appointment booked')).toBeVisible();
    await student.getByRole('button', { name: 'Book another' }).click();
    await expect(rows(card(student, 'My appointments'), topic)).toContainText('APPROVED');
  });

  await test.step('3 (US-13): Instructor grants a lab approval', async () => {
    await openMenu(instructor, 'Lab approvals');
    await pick(card(instructor, 'Office-hour meetings').getByPlaceholder('Select date'), pickerDate(office.day));
    await rows(card(instructor, 'Office-hour meetings'), topic).getByRole('button', { name: 'Grant lab approval' }).click();
    const dialog = instructor.getByRole('dialog', { name: 'Grant lab approval' });
    await dialog.getByLabel('Device category').fill(category);
    const validUntil = await dialog.getByLabel('Valid until').inputValue(); // the form suggests three months
    await dialog.getByRole('button', { name: 'Grant' }).click();
    await expect(rows(card(instructor, 'Approvals I granted'), category)).toContainText(validUntil);
  });

  await test.step('4 (US-14): Assistant records the training after it has started', async () => {
    await assistant.waitForTimeout(Math.max(0, trainingStart - Date.now()) + 2_000);
    await openMenu(assistant, 'Trainings'); // opens on today
    await rows(card(assistant, 'Training appointments'), training.topic)
      .getByRole('button', { name: 'Record training completed' }).click();
    await assistant.getByRole('button', { name: 'Record', exact: true }).click();
    const authorizations = assistant.getByRole('tabpanel', { name: /Training authorizations/ });
    await expect(rows(authorizations, category)).toContainText(/\d{2} [A-Z][a-z]{2} \d{4}/); // "Valid until"

    await openMenu(instructor, 'Notifications');
    await expect(rows(instructor, 'Training granted', category)).toHaveCount(1);
  });

  const from = new Date(dayStart(7).getTime() + 10 * 60 * MINUTE_MS);
  const to = new Date(from.getTime() + 60 * MINUTE_MS);

  await test.step('5 (US-06): Student requests the device', async () => {
    await openMenu(student, 'Reserve lab equipment');
    await student.getByLabel('Device or room').fill(device);
    await student.locator('.ant-select-item-option').filter({ hasText: device }).click();
    await student.getByLabel('Purpose').fill('E2E test');
    await pick(student.getByPlaceholder('Start date'), labDateTime(from));
    await student.getByPlaceholder('End date').fill(labDateTime(to));
    await student.getByRole('button', { name: 'OK' }).click(); // Enter would also submit the form
    await student.getByRole('button', { name: 'Send request' }).click();
    await expect(student.getByText('Reservation request sent')).toBeVisible();
    await expect(student.getByText(/status PENDING/)).toBeVisible();
  });

  await test.step('6 (US-08): Assistant approves the request', async () => {
    await openMenu(assistant, 'Lab requests');
    const request_ = rows(assistant, device);
    await request_.getByRole('button', { name: 'Approve' }).click();
    await assistant.getByRole('tooltip').getByRole('button', { name: 'Approve' }).click();
    await expect(assistant.getByText('Approved. The student gets a notification.')).toBeVisible();
    await expect(request_).toHaveCount(0);

    await openMenu(student, 'Notifications');
    await expect(rows(student, 'Approved', 'lab reservation').first()).toBeVisible();
  });
});
