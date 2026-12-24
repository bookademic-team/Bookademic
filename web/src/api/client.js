// Single place for API calls and error-code -> message mapping (docs/ui-screens.md).
const BASE_URL = import.meta.env.VITE_API_BASE_URL ?? 'http://localhost:8080/api/v1';
const TOKEN_KEY = 'bookademic.token';

export const ERROR_MESSAGES = {
  INVALID_INTERVAL: 'The end time must be after the start time.',
  EMAIL_DOMAIN_NOT_ALLOWED: 'Only school e-mail addresses are accepted.',
  EMAIL_ALREADY_REGISTERED: 'An account with this e-mail already exists. Please sign in.',
  UNAUTHORIZED: 'Your session has expired. Please sign in again.',
  FORBIDDEN: 'You do not have permission to access this page.',
  NOT_FOUND: 'The record you are looking for was not found.',
  LAB_APPROVAL_REQUIRED: 'You need an active lab approval from an instructor for this device category.',
  TRAINING_REQUIRED: 'You need a completed training for this device category.',
  RESOURCE_IN_MAINTENANCE: 'This device is under maintenance and cannot be reserved.',
  SLOT_UNAVAILABLE: 'The selected time is already taken. Please choose another time.',
  DAILY_APPOINTMENT_LIMIT:
    'You can book only one appointment per day with the same staff member (instructor or research assistant).',
  CANCELLATION_WINDOW_PASSED: 'A record that has already started cannot be cancelled.',
  INVALID_STATE_TRANSITION: "This record's status does not allow this action. Please refresh the page.",
  INVALID_HANDOVER_CODE: 'The check-out code is invalid or has expired.',
  SCHEDULE_OVERLAP: 'This time range overlaps with one of your existing office hours.',
  NO_AVAILABLE_SLOT: 'There is no free slot left in the selected support hour.',
  DUPLICATE_SERIAL_NUMBER: 'A resource with this serial number already exists.',
  NOT_A_TRAINING_APPOINTMENT: 'Only a training appointment can be recorded as a completed training.',
  TRAINING_ALREADY_GRANTED: 'This student is already authorized for this device category.',
  TOO_MANY_REQUESTS: 'Too many login attempts. Please try again in a minute.',
};
const FALLBACK_MESSAGE = 'Something went wrong. Please try again.';

export class ApiError extends Error {
  constructor(status, code, message, problem) {
    super(message);
    this.status = status;
    this.code = code;
    this.problem = problem;
  }
}

export const tokenStore = {
  get: () => sessionStorage.getItem(TOKEN_KEY),
  set: (t) => sessionStorage.setItem(TOKEN_KEY, t),
  clear: () => sessionStorage.removeItem(TOKEN_KEY),
};

let onUnauthorized = () => {};
export function setUnauthorizedHandler(fn) {
  onUnauthorized = fn;
}

async function request(method, path, body) {
  const headers = { Accept: 'application/json, application/problem+json' };
  if (body !== undefined) headers['Content-Type'] = 'application/json';
  const token = tokenStore.get();
  if (token) headers.Authorization = `Bearer ${token}`;

  const res = await fetch(`${BASE_URL}${path}`, {
    method,
    headers,
    body: body !== undefined ? JSON.stringify(body) : undefined,
  });

  if (res.status === 204) return null;
  const data = await res.json().catch(() => null);
  if (res.ok) return data;

  // RFC 9457 problem details: { status, title, detail, code }
  const code = data?.code ?? (res.status === 401 ? 'UNAUTHORIZED' : res.status === 403 ? 'FORBIDDEN' : undefined);
  const message = ERROR_MESSAGES[code] ?? data?.detail ?? FALLBACK_MESSAGE;
  if (res.status === 401) onUnauthorized();
  throw new ApiError(res.status, code, message, data);
}

export const api = {
  get: (path) => request('GET', path),
  post: (path, body) => request('POST', path, body),
  put: (path, body) => request('PUT', path, body),
  patch: (path, body) => request('PATCH', path, body),
  delete: (path) => request('DELETE', path),
};
