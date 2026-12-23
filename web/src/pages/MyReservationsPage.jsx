import { QuestionCircleOutlined, ReloadOutlined, StopOutlined } from '@ant-design/icons';
import { Alert, App, Button, Flex, Input, Modal, Segmented, Table, Tag, Typography } from 'antd';
import dayjs from 'dayjs';
import { useCallback, useEffect, useState } from 'react';
import { api } from '../api/client';
import HelpAppointmentModal from '../components/HelpAppointmentModal';
import RelatedReservation from '../components/RelatedReservation';

// SCR-02 My reservations – US-09 (#13), Sıla. STUDENT only.
// GET /reservations returns only the caller's own lab reservations and appointments (US-08 list endpoint).
// POST /reservations/{id}/cancel cancels one before it starts; the reason is optional (FR-M2-10).
// US-22 (#26), Mürsel: "Get help" on an own approved or checked-in lab reservation; a help appointment shows the
// device and time of its reservation (relatedReservationId of GET /appointments/my).

const KIND_LABELS = { LAB: 'Lab reservation', APPOINTMENT: 'Appointment' };
const STATUS_COLORS = {
  PENDING: 'gold',
  APPROVED: 'green',
  REJECTED: 'red',
  CANCELLED: 'default',
  CHECKED_IN: 'cyan',
  COMPLETED: 'blue',
  NO_SHOW: 'volcano', // ADR-0008: approved lab reservation that was never picked up
};

// Same rule as the API: only PENDING or APPROVED, and only before the start time.
const canCancel = (r) => ['PENDING', 'APPROVED'].includes(r.status) && dayjs(r.startsAt).isAfter(dayjs());
// Same rule as the API (FR-M4-09); an approved reservation that is already over is not offered.
const canGetHelp = (r) =>
  r.kind === 'LAB' && (r.status === 'CHECKED_IN' || (r.status === 'APPROVED' && dayjs(r.endsAt).isAfter(dayjs())));
const isUpcoming = (r) => ['PENDING', 'APPROVED', 'CHECKED_IN'].includes(r.status) && dayjs(r.endsAt).isAfter(dayjs());

export default function MyReservationsPage() {
  const { message } = App.useApp();
  const [view, setView] = useState('upcoming');
  const [items, setItems] = useState([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState(null);
  const [reloadKey, setReloadKey] = useState(0);
  const [cancelling, setCancelling] = useState(null); // the reservation in the dialog
  const [reason, setReason] = useState('');
  const [helping, setHelping] = useState(null); // the lab reservation in the help dialog
  const [related, setRelated] = useState({}); // appointment id → lab reservation id (US-22)
  const [saving, setSaving] = useState(false);

  // State is set only in the promise callbacks, never synchronously in the effect body.
  useEffect(() => {
    let ignore = false;
    api
      .get('/reservations')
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
    // Extra information only: without it the list still works.
    api
      .get('/appointments/my')
      .then((data) => {
        if (ignore) return;
        const links = (data ?? []).filter((a) => a.relatedReservationId);
        setRelated(Object.fromEntries(links.map((a) => [a.id, a.relatedReservationId])));
      })
      .catch(() => {
        if (!ignore) setRelated({});
      });
    return () => {
      ignore = true;
    };
  }, [reloadKey]);

  const reload = useCallback(() => {
    setLoading(true);
    setReloadKey((k) => k + 1);
  }, []);

  const openDialog = (reservation) => {
    setReason('');
    setCancelling(reservation);
  };

  const confirmCancel = async () => {
    setSaving(true);
    try {
      const trimmed = reason.trim();
      await api.post(`/reservations/${cancelling.id}/cancel`, trimmed ? { reason: trimmed } : undefined);
      message.success('Cancelled. The time is free again.');
      setCancelling(null);
      reload();
    } catch (e) {
      // 409 CANCELLATION_WINDOW_PASSED / INVALID_STATE_TRANSITION: the list is out of date, so refresh it.
      message.error(e.message);
      setCancelling(null);
      reload();
    } finally {
      setSaving(false);
    }
  };

  const columns = [
    {
      title: 'Type',
      dataIndex: 'kind',
      width: 150,
      render: (kind) => KIND_LABELS[kind] ?? kind,
    },
    {
      title: 'Date and time',
      dataIndex: 'startsAt',
      width: 210,
      render: (start, r) => `${dayjs(start).format('DD.MM.YYYY HH:mm')}–${dayjs(r.endsAt).format('HH:mm')}`,
    },
    {
      title: 'Purpose / topic',
      dataIndex: 'purpose',
      render: (p, r) => (
        <>
          {p ?? '–'}
          {related[r.id] && <RelatedReservation reservationId={related[r.id]} />}
        </>
      ),
    },
    {
      title: 'Status',
      dataIndex: 'status',
      width: 120,
      render: (s) => <Tag color={STATUS_COLORS[s]}>{s}</Tag>,
    },
    {
      title: '',
      key: 'actions',
      width: 210,
      render: (_, r) => (
        <Flex gap={8} justify="flex-end">
          {canGetHelp(r) && (
            <Button size="small" icon={<QuestionCircleOutlined />} onClick={() => setHelping(r)}>
              Get help
            </Button>
          )}
          {canCancel(r) && (
            <Button danger size="small" icon={<StopOutlined />} onClick={() => openDialog(r)}>
              Cancel
            </Button>
          )}
        </Flex>
      ),
    },
  ];

  const shown = view === 'upcoming' ? items.filter(isUpcoming) : items;

  return (
    <>
      <Flex justify="space-between" align="center" wrap gap={8}>
        <Typography.Title level={3} style={{ margin: 0 }}>
          My reservations
        </Typography.Title>
        <Flex gap={8}>
          <Segmented
            value={view}
            onChange={setView}
            options={[
              { value: 'upcoming', label: 'Upcoming' },
              { value: 'all', label: 'All' },
            ]}
          />
          <Button icon={<ReloadOutlined />} onClick={reload} loading={loading}>
            Refresh
          </Button>
        </Flex>
      </Flex>

      {error && <Alert type="error" showIcon title={error} style={{ marginTop: 16 }} />}

      <Table
        style={{ marginTop: 16 }}
        rowKey="id"
        size="small"
        loading={loading}
        columns={columns}
        dataSource={shown}
        pagination={{ pageSize: 10, hideOnSinglePage: true }}
        locale={{ emptyText: view === 'upcoming' ? 'You have no upcoming reservations.' : 'You have no reservations yet.' }}
      />

      <Modal
        open={cancelling !== null}
        title="Cancel this booking?"
        okText="Cancel booking"
        okButtonProps={{ danger: true, loading: saving }}
        cancelText="Keep it"
        onOk={confirmCancel}
        onCancel={() => setCancelling(null)}
        destroyOnHidden
      >
        {cancelling && (
          <Typography.Paragraph>
            {KIND_LABELS[cancelling.kind]} on {dayjs(cancelling.startsAt).format('DD.MM.YYYY HH:mm')}. The time becomes
            free for others at once. This cannot be undone.
          </Typography.Paragraph>
        )}
        <Input.TextArea
          value={reason}
          onChange={(e) => setReason(e.target.value)}
          maxLength={500}
          showCount
          rows={3}
          placeholder="Reason (optional)"
        />
      </Modal>

      {helping && (
        <HelpAppointmentModal
          reservation={helping}
          onClose={() => setHelping(null)}
          onBooked={() => {
            setHelping(null);
            reload();
          }}
        />
      )}
    </>
  );
}
