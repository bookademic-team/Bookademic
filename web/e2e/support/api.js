// API helpers for the "Given" steps (docs/test/e2e-scenarios.md, §1). "When" steps are done in the browser.
import { expect } from '@playwright/test';
import { dayStart, isoDate, toMinutes, weekdayOf } from './time.js';
/* global process */

const API = process.env.E2E_API_URL ?? 'http://localhost:8080/api/v1';
export const PASSWORD = 'Demo1234!';

/** The seeded demo accounts (backend 001_demo_users.sql). */
export const USERS = {
  student: { email: 'demo.student1@ankarabilim.edu.tr', name: 'Deniz Demo', role: 'STUDENT' },
  instructor: { email: 'demo.instructor1@ankarabilim.edu.tr', name: 'Kaan Hoca', role: 'INSTRUCTOR' },
  assistant: { email: 'demo.assistant1@ankarabilim.edu.tr', name: 'Selin Asistan', role: 'RESEARCH_ASSISTANT' },
};

/** Logs a demo user in: `{ id, get(path), post(path, data) }`. A call that is not 2xx fails the test. */
export async function apiAs(request, user) {
  const res = await request.post(`${API}/auth/login`, { data: { email: user.email, password: PASSWORD } });
  expect(res.ok(), `login ${user.email}: ${res.status()}`).toBeTruthy();
  const token = (await res.json()).accessToken;

  const call = async (method, path, data) => {
    const r = await request.fetch(`${API}${path}`, { method, data, headers: { Authorization: `Bearer ${token}` } });
    expect(r.ok(), `${method} ${path}: ${r.status()} ${await r.text()}`).toBeTruthy();
    return r.status() === 204 ? null : r.json();
  };
  return {
    id: JSON.parse(atob(token.split('.')[1].replace(/-/g, '+').replace(/_/g, '/'))).sub,
    get: (path) => call('GET', path),
    post: (path, data) => call('POST', path, data),
  };
}

/** The active weekly hours of a host. */
export const hoursOf = async (api, hostId) =>
  (await api.get(`/office-hours?hostId=${hostId}`)).filter((h) => h.active);

/** Istanbul dates on which the student already has an approved appointment with the host (daily limit, US-18). */
export const busyDates = async (student, hostId) =>
  new Set((await student.get('/appointments/my?status=APPROVED')).filter((a) => a.hostId === hostId).map((a) => isoDate(a.startsAt)));

/**
 * A free time of the host on one of the next 14 days, from tomorrow: `{ day, start }`, start in minutes. It never
 * overlaps hours of the host (409 SCHEDULE_OVERLAP), never falls on a weekday of today (the near training slot of the
 * setup project), and avoids `busy` dates.
 */
export async function freeTime(api, hostId, minutes, busy = new Set()) {
  const hours = await hoursOf(api, hostId);
  for (let n = 1; n <= 14; n++) {
    const day = dayStart(n);
    if (weekdayOf(day) === weekdayOf(dayStart()) || busy.has(isoDate(day))) continue;
    const taken = hours.filter((h) => h.dayOfWeek === weekdayOf(day));
    for (let start = 7 * 60; start + minutes <= 21 * 60; start += 20) {
      if (taken.every((h) => start + minutes <= toMinutes(h.startTime) || start >= toMinutes(h.endTime))) return { day, start };
    }
  }
  throw new Error('No free time in the next 14 days. Start from a new database: docker compose down -v');
}
