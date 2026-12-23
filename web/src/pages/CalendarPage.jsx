import { LeftOutlined, ReloadOutlined, RightOutlined } from '@ant-design/icons';
import { Alert, Button, DatePicker, Flex, Table, Tag, Typography } from 'antd';
import dayjs from 'dayjs';
import { useCallback, useEffect, useState } from 'react';
import { api } from '../api/client';

// SCR-02 Calendar – US-10 (#14), Emir. STUDENT only.
// GET /me/calendar?from=&to= returns the caller's own appointments, trainings and lab reservations
// in the selected week, already in time order (FR-M2-11). Cancelling stays on "My reservations" (US-09).

// The type label of one entry: appointments are told apart by the schedule type of their hour.
const TYPES = {
  LAB: { label: 'Lab reservation', color: 'purple' },
  OFFICE_HOUR: { label: 'Appointment', color: 'blue' },
  SUPPORT: { label: 'Support appointment', color: 'geekblue' },
  TRAINING: { label: 'Training', color: 'orange' },
};
const typeOf = (entry) =>
  entry.kind === 'LAB' ? TYPES.LAB : (TYPES[entry.scheduleType] ?? { label: 'Appointment', color: 'blue' });

const STATUS_COLORS = {
  PENDING: 'gold',
  APPROVED: 'green',
  REJECTED: 'red',
  CANCELLED: 'default',
  CHECKED_IN: 'cyan',
  COMPLETED: 'blue',
  NO_SHOW: 'volcano', // ADR-0008: approved lab reservation that was never picked up
};

// Weeks start on Monday (Turkish academic week), whatever the browser locale says.
const mondayOf = (d) => dayjs(d).startOf('day').subtract((dayjs(d).day() + 6) % 7, 'day');

export default function CalendarPage() {
  const [weekStart, setWeekStart] = useState(() => mondayOf(dayjs()));
  const [items, setItems] = useState([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState(null);
  const [reloadKey, setReloadKey] = useState(0);

  const weekEnd = weekStart.add(7, 'day');

  // State is set only in the promise callbacks, never synchronously in the effect body.
  useEffect(() => {
    let ignore = false;
    const from = encodeURIComponent(weekStart.toISOString());
    const to = encodeURIComponent(weekStart.add(7, 'day').toISOString());
    api
      .get(`/me/calendar?from=${from}&to=${to}`)
      .then((data) => {
        if (ignore) return;
        setItems(data ?? []);
        setError(null);
      })
      .catch((e) => {
        if (!ignore) setError(e.message);
      })
      .finally(() => {
        if (!ignore) setLoading(false);
      });
    return () => {
      ignore = true;
    };
  }, [weekStart, reloadKey]);

  const goTo = useCallback((monday) => {
    setLoading(true);
    setWeekStart(monday);
  }, []);

  const reload = () => {
    setLoading(true);
    setReloadKey((k) => k + 1);
  };

  const columns = [
    {
      title: 'Day',
      dataIndex: 'startsAt',
      key: 'day',
      width: 150,
      render: (start) => dayjs(start).format('ddd DD.MM.YYYY'),
    },
    {
      title: 'Time',
      key: 'time',
      width: 120,
      render: (_, e) => `${dayjs(e.startsAt).format('HH:mm')}–${dayjs(e.endsAt).format('HH:mm')}`,
    },
    {
      title: 'Type',
      key: 'type',
      width: 180,
      render: (_, e) => {
        const t = typeOf(e);
        return <Tag color={t.color}>{t.label}</Tag>;
      },
    },
    { title: 'Title', dataIndex: 'title' },
    {
      title: 'Status',
      dataIndex: 'status',
      width: 120,
      render: (s) => <Tag color={STATUS_COLORS[s]}>{s}</Tag>,
    },
  ];

  const isThisWeek = weekStart.isSame(mondayOf(dayjs()), 'day');

  return (
    <>
      <Flex justify="space-between" align="center" wrap gap={8}>
        <Typography.Title level={3} style={{ margin: 0 }}>
          My calendar
        </Typography.Title>
        <Flex gap={8} align="center" wrap>
          <Button icon={<LeftOutlined />} aria-label="Previous week" onClick={() => goTo(weekStart.subtract(7, 'day'))} />
          <DatePicker
            allowClear={false}
            value={weekStart}
            format={() => `${weekStart.format('DD.MM')} – ${weekEnd.subtract(1, 'day').format('DD.MM.YYYY')}`}
            onChange={(d) => d && goTo(mondayOf(d))}
            aria-label="Week"
          />
          <Button icon={<RightOutlined />} aria-label="Next week" onClick={() => goTo(weekStart.add(7, 'day'))} />
          <Button disabled={isThisWeek} onClick={() => goTo(mondayOf(dayjs()))}>
            This week
          </Button>
          <Button icon={<ReloadOutlined />} onClick={reload} loading={loading}>
            Refresh
          </Button>
        </Flex>
      </Flex>

      {error && <Alert type="error" showIcon title={error} style={{ marginTop: 16 }} />}

      <Table
        style={{ marginTop: 16 }}
        rowKey="reservationId"
        size="small"
        loading={loading}
        columns={columns}
        dataSource={items}
        pagination={false}
        locale={{ emptyText: 'You have no bookings in this week.' }}
      />
    </>
  );
}
