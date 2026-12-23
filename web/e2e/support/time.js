// Istanbul is UTC+3 all year (no daylight saving). The tests calculate with it, whatever the time zone of the machine is.
const IST_MS = 3 * 60 * 60 * 1000;
export const MINUTE_MS = 60 * 1000;
export const DAY_MS = 24 * 60 * MINUTE_MS;

const WEEKDAYS = ['SUNDAY', 'MONDAY', 'TUESDAY', 'WEDNESDAY', 'THURSDAY', 'FRIDAY', 'SATURDAY'];
const MONTHS = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'];
const ist = (date) => new Date(new Date(date).getTime() + IST_MS); // read with getUTC*()
const pad = (n) => String(n).padStart(2, '0');

/** 00:00 Istanbul of the day `days` after today. */
export const dayStart = (days = 0) => new Date(Math.floor((Date.now() + IST_MS) / DAY_MS) * DAY_MS - IST_MS + days * DAY_MS);
/** Istanbul date, e.g. "2026-12-30". */
export const isoDate = (date) => ist(date).toISOString().slice(0, 10);
/** Weekday as in the API, e.g. "MONDAY". */
export const weekdayOf = (date) => WEEKDAYS[ist(date).getUTCDay()];
/** Minutes since 00:00 Istanbul. */
export const minutesOf = (date) => ist(date).getUTCHours() * 60 + ist(date).getUTCMinutes();
/** "HH:mm" → minutes, and back. */
export const toMinutes = (hhmm) => Number(hhmm.slice(0, 2)) * 60 + Number(hhmm.slice(3, 5));
export const hhmm = (minutes) => `${pad(Math.floor(minutes / 60))}:${pad(minutes % 60)}`;

/** Date as in the date pickers, e.g. "30 Dec 2026". */
export const pickerDate = (date) => {
  const d = ist(date);
  return `${pad(d.getUTCDate())} ${MONTHS[d.getUTCMonth()]} ${d.getUTCFullYear()}`;
};
/** Date and time as in the lab screens, e.g. "30.12.2026 10:00". */
export const labDateTime = (date) => {
  const d = ist(date);
  return `${pad(d.getUTCDate())}.${pad(d.getUTCMonth() + 1)}.${d.getUTCFullYear()} ${hhmm(minutesOf(date))}`;
};
