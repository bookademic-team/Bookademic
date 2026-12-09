import { useCallback, useEffect, useState } from 'react';
import { Alert, Button, Card, DatePicker, Space, Table, Tag, Typography } from 'antd';
import { ReloadOutlined } from '@ant-design/icons';
import dayjs from 'dayjs';
import { api } from '../api/client';

// SCR-05 Daily Appointments – US-19 (#23). (The lab-approval part of SCR-05 is US-13.)
// GET /appointments/incoming?date=YYYY-MM-DD → the caller's own appointments of that day, in time order.
const TYPE_LABELS = { OFFICE_HOUR: 'Office hour', SUPPORT: 'Support hour', TRAINING: 'Training hour' };
const TYPE_COLORS = { OFFICE_HOUR: 'blue', SUPPORT: 'green', TRAINING: 'purple' };
const STATUS_COLORS = { APPROVED: 'green', CHECKED_IN: 'cyan', COMPLETED: 'blue', CANCELLED: 'default' };
const time = (iso) => dayjs(iso).format('HH:mm');
// The API has no student name yet (Identity lookup comes later), so the short id is shown instead.
const student = (a) => a.studentName ?? `Student ${a.studentId.slice(0, 8)}`;

const columns = [
  { title: 'Time', dataIndex: 'startsAt', width: 120, render: (v, r) => `${time(v)}–${time(r.endsAt)}` },
  { title: 'Student', key: 'student', width: 170, render: (_, r) => student(r) },
  { title: 'Topic', dataIndex: 'topic' },
  { title: 'Type', dataIndex: 'scheduleType', width: 130, render: (t) => <Tag color={TYPE_COLORS[t]}>{TYPE_LABELS[t]}</Tag> },
  { title: 'Location', dataIndex: 'location', width: 110 },
  { title: 'Status', dataIndex: 'status', width: 120, render: (s) => <Tag color={STATUS_COLORS[s]}>{s}</Tag> },
];

export default function TodayAppointmentsPage() {
  const [date, setDate] = useState(() => dayjs());
  const [appointments, setAppointments] = useState([]);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState(null);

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
          columns={columns}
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
    </>
  );
}
