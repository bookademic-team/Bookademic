import dayjs from 'dayjs';

/** "Fri 25.12.2026 11:00–11:20", for a slot or an appointment. */
export const slotLabel = (s) => `${dayjs(s.startsAt).format('ddd DD.MM.YYYY HH:mm')}–${dayjs(s.endsAt).format('HH:mm')}`;
