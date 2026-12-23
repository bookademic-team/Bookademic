import { useCallback, useEffect, useState } from 'react';
import { Alert, Button, Card, DatePicker, Space, Table, Tag, Typography } from 'antd';
import { ReloadOutlined, SwapOutlined } from '@ant-design/icons';
import dayjs from 'dayjs';
import { api } from '../api/client';
import { useAuth } from '../auth/AuthContext';
import { ROLES } from '../auth/roles';
import RedirectAppointmentModal from '../components/RedirectAppointmentModal';
import RelatedReservation from '../components/RelatedReservation';

// SCR-05 Daily Appointments – US-19 (#23). (The lab-approval part of SCR-05 is US-13.)
// GET /appointments/incoming?date=YYYY-MM-DD → the caller's own appointments of that day, in time order.
// US-21 (#25): an INSTRUCTOR can redirect an approved office-hour appointment that has not started to a research
// assistant's support hours ("Redirect to assistant", SCR-10).
// US-22 (#26): a help appointment also shows the device and time of the student's lab reservation.
const TYPE_LABELS = { OFFICE_HOUR: 'Office hour', SUPPORT: 'Support hour', TRAINING: 'Training hour' };
const TYPE_COLORS = { OFFICE_HOUR: 'blue', SUPPORT: 'green', TRAINING: 'purple' };
const STATUS_COLORS = { APPROVED: 'green', CHECKED_IN: 'cyan', COMPLETED: 'blue', CANCELLED: 'default' };
const time = (iso) => dayjs(iso).format('HH:mm');
// The API has no student name yet (Identity lookup comes later), so the short id is shown instead.
const student = (a) => a.studentName ?? `Student ${a.studentId.slice(0, 8)}`;

const columns = [
  { title: 'Time', dataIndex: 'startsAt', width: 120, render: (v, r) => `${time(v)}–${time(r.endsAt)}` },
  { title: 'Student', key: 'student', width: 170, render: (_, r) => student(r) },
  {
    title: 'Topic',
    dataIndex: 'topic',
    render: (topic, a) => (
      <>
        {topic}
        {a.relatedReservationId && <RelatedReservation reservationId={a.relatedReservationId} />}
      </>
    ),
  },
  { title: 'Type', dataIndex: 'scheduleType', width: 130, render: (t) => <Tag color={TYPE_COLORS[t]}>{TYPE_LABELS[t]}</Tag> },
  { title: 'Location', dataIndex: 'location', width: 110 },
  { title: 'Status', dataIndex: 'status', width: 120, render: (s) => <Tag color={STATUS_COLORS[s]}>{s}</Tag> },
];

// Same rule as the API: only an APPROVED office-hour appointment, before it starts.
const canRedirect = (a) => a.scheduleType === 'OFFICE_HOUR' && a.status === 'APPROVED' && dayjs(a.startsAt).isAfter(dayjs());

export default function TodayAppointmentsPage() {
  const [date, setDate] = useState(() => dayjs());
  const [appointments, setAppointments] = useState([]);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState(null);
  const [redirecting, setRedirecting] = useState(null); // the appointment in the redirect dialog
  const { user } = useAuth();
  const isInstructor = user?.role === ROLES.INSTRUCTOR;

  const load = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      setAppointments(await api.get(`/appointments/incoming?date=${date.format('YYYY-MM-DD')}`));
    } catch (e) {
      setError(e.message);
      setAppointments([]);
    } finally {
      setLoading(false);
    }
  }, [date]);

  useEffect(() => {
    // eslint-disable-next-line react-hooks/set-state-in-effect -- load the appointments of the chosen day
    load();
  }, [load]);

  // The API returns them in time order; cancelled ones are shown in their own table.
  const active = appointments.filter((a) => a.status !== 'CANCELLED');
  const cancelled = appointments.filter((a) => a.status === 'CANCELLED');
  const isToday = date.isSame(dayjs(), 'day');

  const activeColumns = isInstructor
    ? [
        ...columns,
        {
          title: '',
          key: 'actions',
          width: 190,
          render: (_, a) =>
            canRedirect(a) ? (
              <Button size="small" icon={<SwapOutlined />} onClick={() => setRedirecting(a)}>
                Redirect to assistant
              </Button>
            ) : null,
        },
      ]
    : columns;

  return (
    <>
      <Typography.Title level={3}>{isToday ? "Today's appointments" : 'Appointments'}</Typography.Title>
      <Space style={{ marginBottom: 16 }} wrap>
        <DatePicker value={date} onChange={(d) => setDate(d ?? dayjs())} allowClear={false} format="DD MMM YYYY" />
        <Button onClick={() => setDate(dayjs())} disabled={isToday}>Today</Button>
        <Button icon={<ReloadOutlined />} onClick={load} loading={loading}>Refresh</Button>
      </Space>
      {error && <Alert type="error" title={error} showIcon style={{ marginBottom: 16 }} />}
      <Card title={`Appointments (${active.length})`} style={{ marginBottom: 24 }}>
        <Table
          rowKey="id"
          size="small"
          loading={loading}
          columns={activeColumns}
          dataSource={active}
          pagination={false}
          locale={{ emptyText: 'No appointments on this day.' }}
        />
      </Card>
      <Card title={`Cancelled (${cancelled.length})`}>
        <Table
          rowKey="id"
          size="small"
          loading={loading}
          columns={columns}
          dataSource={cancelled}
          pagination={false}
          locale={{ emptyText: 'No cancelled appointments.' }}
          style={{ opacity: 0.7 }}
        />
      </Card>
      {redirecting && (
        <RedirectAppointmentModal
          appointment={redirecting}
          onClose={() => setRedirecting(null)}
          onRedirected={() => {
            setRedirecting(null);
            load();
          }}
        />
      )}
    </>
  );
}
