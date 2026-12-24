import { ClockCircleOutlined } from '@ant-design/icons';
import { Button, Card, Col, Empty, Row, Skeleton, Statistic, Tag, Typography } from 'antd';
import dayjs from 'dayjs';
import { useEffect, useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { api } from '../api/client';
import { useAuth } from '../auth/AuthContext';
import { ROLES } from '../auth/roles';
import '../theme/home.css';

// Home: a short overview per role, built only from GET endpoints that the other screens already use.
// Every card links to the screen that does the work, so no business rule lives here.
const TYPE_LABELS = { OFFICE_HOUR: 'Office hour', SUPPORT: 'Support hour', TRAINING: 'Training hour' };
const STATUS_COLORS = { APPROVED: 'green', PENDING: 'gold', CHECKED_IN: 'cyan', COMPLETED: 'blue' };
const CLOSED = ['CANCELLED', 'REJECTED', 'NO_SHOW'];

const time = (iso) => dayjs(iso).format('HH:mm');
const when = (iso) => (dayjs(iso).isSame(dayjs(), 'day') ? `Today ${time(iso)}` : dayjs(iso).format('ddd D MMM, HH:mm'));
const student = (a) => a.studentName ?? `Student ${a.studentId.slice(0, 8)}`;
const isOpen = (e) => !CLOSED.includes(e.status);
const notOver = (e) => dayjs(e.endsAt).isAfter(dayjs());
// One failing call must not blank the page: its value is null and shows as "–".
const get = (path) => api.get(path).catch(() => null);
const count = (list, test = () => true) => list?.filter(test).length;

const unreadCard = (unread) => ({ title: 'Unread notifications', value: count(unread), to: '/notifications' });

async function studentHome() {
  const today = dayjs().startOf('day');
  const range = `from=${encodeURIComponent(today.toISOString())}&to=${encodeURIComponent(today.add(14, 'day').toISOString())}`;
  const [calendar, approvals, unread] = await Promise.all([
    get(`/me/calendar?${range}`), get('/lab-approvals?activeOnly=true'), get('/notifications?unreadOnly=true'),
  ]);
  const next = calendar?.filter((e) => isOpen(e) && notOver(e));
  return {
    cards: [
      { title: 'Next 14 days', value: count(next), to: '/calendar' },
      { title: 'Waiting for approval (14 days)', value: count(next, (e) => e.status === 'PENDING'), to: '/my-reservations' },
      { title: 'Active lab approvals', value: count(approvals), to: '/lab' },
      unreadCard(unread),
    ],
    lists: [{
      title: 'Coming up',
      to: '/calendar',
      empty: 'Nothing planned for the next two weeks.',
      items: next?.slice(0, 5).map((e) => ({
        key: e.reservationId, title: e.title, text: when(e.startsAt), status: e.status,
        tag: e.kind === 'LAB' ? 'Lab reservation' : TYPE_LABELS[e.scheduleType],
      })),
    }],
  };
}

/** The list "Requests waiting" and the number of requests, for RESEARCH_ASSISTANT and ADMIN. */
function requestsWaiting(pending, resources) {
  const name = (id) => resources?.find((r) => r.id === id)?.name ?? 'Lab reservation';
  return {
    card: { title: 'Requests waiting', value: count(pending), to: '/lab/requests' },
    list: {
      title: 'Requests waiting',
      to: '/lab/requests',
      empty: 'No request is waiting.',
      items: pending?.slice(0, 5).map((r) => ({
        key: r.id, title: name(r.resourceId), text: [when(r.startsAt), r.purpose].filter(Boolean).join(' · '), status: r.status,
      })),
    },
  };
}

async function staffHome(user) {
  const isAssistant = user.role === ROLES.RESEARCH_ASSISTANT;
  const [incoming, hours, pending, resources, unread] = await Promise.all([
    get(`/appointments/incoming?date=${dayjs().format('YYYY-MM-DD')}`),
    get(`/office-hours?hostId=${encodeURIComponent(user.id)}`),
    isAssistant ? get('/reservations?kind=LAB&status=PENDING') : null,
    isAssistant ? get('/resources') : null,
    get('/notifications?unreadOnly=true'),
  ]);
  const today = incoming?.filter(isOpen);
  const next = today?.filter(notOver);
  const requests = requestsWaiting(pending, resources);
  const todayList = {
    title: 'Rest of today',
    to: '/office-hours/today',
    empty: 'No more appointments today.',
    items: next?.slice(0, 5).map((a) => ({
      key: a.id, title: `${student(a)} · ${a.topic}`, text: `${time(a.startsAt)}–${time(a.endsAt)} · ${a.location}`,
      tag: TYPE_LABELS[a.scheduleType], status: a.status,
    })),
  };
  return {
    cards: [
      { title: 'Appointments today', value: count(today), to: '/office-hours/today' },
      { title: 'Weekly hours', value: count(hours, (h) => h.active), to: '/office-hours/weekly' },
      ...(isAssistant ? [requests.card] : []),
      unreadCard(unread),
    ],
    lists: isAssistant ? [todayList, requests.list] : [todayList],
  };
}

/** True when the day cancellation (US-20) cancelled today's slots of this weekly hour. A failed call counts as not cancelled. */
async function isCancelledToday(schedule) {
  const start = dayjs().startOf('day');
  const range = `from=${encodeURIComponent(start.toISOString())}&to=${encodeURIComponent(start.add(1, 'day').toISOString())}`;
  // "some": slots that had already started when the day was cancelled are not marked.
  const slots = await get(`/office-hours/${schedule.id}/slots?${range}&onlyAvailable=false`);
  return slots?.some((s) => s.cancelled) ?? false;
}

async function officeHome(user) {
  const isAdmin = user.role === ROLES.ADMIN;
  const [hours, pending, resources, unread] = await Promise.all([
    get('/office-hours'),
    isAdmin ? get('/reservations?kind=LAB&status=PENDING') : null,
    isAdmin ? get('/resources') : null,
    get('/notifications?unreadOnly=true'),
  ]);
  const today = dayjs().format('dddd').toUpperCase();
  const active = hours?.filter((h) => h.active);
  const planned = active?.filter((h) => h.dayOfWeek === today).sort((a, b) => a.startTime.localeCompare(b.startTime));
  const cancelled = await Promise.all((planned ?? []).map(isCancelledToday));
  const todays = planned?.filter((_, i) => !cancelled[i]);
  const requests = requestsWaiting(pending, resources);
  const maintenance = {
    title: 'In maintenance', value: count(resources, (r) => r.status === 'MAINTENANCE'), to: '/resources/manage',
  };
  const hoursList = {
    title: 'Hours today',
    to: '/office-hours/cancellations',
    empty: 'No hours today.',
    items: todays?.slice(0, 5).map((h) => ({
      key: h.id, title: `${h.startTime}–${h.endTime} · ${h.location}`, text: h.hostName ?? `Host ${h.hostId.slice(0, 8)}`,
      tag: TYPE_LABELS[h.type],
    })),
  };
  return {
    cards: [
      { title: 'Hours today', value: count(todays), to: '/office-hours/cancellations' },
      ...(isAdmin ? [requests.card, maintenance] : [{ title: 'Weekly hours in total', value: count(active), to: '/office-hours/cancellations' }]),
      unreadCard(unread),
    ],
    lists: isAdmin ? [hoursList, requests.list] : [hoursList],
  };
}

function loadHome(user) {
  if (user.role === ROLES.STUDENT) return studentHome();
  if (user.role === ROLES.INSTRUCTOR || user.role === ROLES.RESEARCH_ASSISTANT) return staffHome(user);
  return officeHome(user);
}

function ItemList({ items, empty }) {
  if (!items) return <Typography.Text type="secondary">This list could not be loaded. Please refresh the page.</Typography.Text>;
  if (items.length === 0) return <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description={empty} />;
  return (
    <ul className="home-list">
      {items.map((it) => (
        <li key={it.key}>
          <ClockCircleOutlined className="home-list-icon" />
          <div className="home-list-body">
            <Typography.Text strong>{it.title}</Typography.Text>
            <div className="home-list-text">
              <Typography.Text type="secondary">{it.text}</Typography.Text>
              {it.tag && <Tag>{it.tag}</Tag>}
            </div>
          </div>
          {it.status && <Tag color={STATUS_COLORS[it.status]}>{it.status}</Tag>}
        </li>
      ))}
    </ul>
  );
}

export default function HomePage() {
  const { user } = useAuth();
  const navigate = useNavigate();
  const [home, setHome] = useState(null);

  // State is set only in the promise callback, never synchronously in the effect body.
  useEffect(() => {
    if (!user) return undefined;
    let ignore = false;
    // loadHome never rejects: every call falls back to null.
    void loadHome(user).then((data) => {
      if (!ignore) setHome(data);
    });
    return () => {
      ignore = true;
    };
  }, [user]);

  return (
    <>
      <Typography.Title level={3} style={{ marginBottom: 4 }}>Welcome, {user?.fullName ?? user?.email}</Typography.Title>
      <Typography.Text type="secondary">{dayjs().format('dddd, D MMMM YYYY')}</Typography.Text>

      {home ? (
        <>
          <div className="home-cards">
            {home.cards.map((c) => (
              <button key={c.title} type="button" className="home-card" onClick={() => navigate(c.to)}>
                <Statistic title={c.title} value={c.value ?? '–'} />
              </button>
            ))}
          </div>
          <Row gutter={[16, 16]}>
            {home.lists.map((l) => (
              <Col key={l.title} xs={24} lg={24 / home.lists.length}>
                <Card title={l.title} extra={<Button type="link" onClick={() => navigate(l.to)}>See all</Button>}>
                  <ItemList items={l.items} empty={l.empty} />
                </Card>
              </Col>
            ))}
          </Row>
        </>
      ) : (
        <Skeleton active style={{ marginTop: 24 }} />
      )}
    </>
  );
}
