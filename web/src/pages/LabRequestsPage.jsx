import { CheckOutlined, CloseOutlined, HistoryOutlined, ReloadOutlined } from '@ant-design/icons';
import { Alert, App, Button, Flex, Input, Modal, Popconfirm, Space, Switch, Table, Tabs, Tag, Timeline, Typography } from 'antd';
import dayjs from 'dayjs';
import { useCallback, useEffect, useState } from 'react';
import { api } from '../api/client';
import { useAuth } from '../auth/AuthContext';
import { ROLES } from '../auth/roles';
import HandoverActions from '../components/HandoverActions';

// SCR-08 approval part – US-08 (#12), Mürsel. RESEARCH_ASSISTANT and ADMIN.
// Tab 1 "Lab requests": GET /reservations?kind=LAB (+ status) → approve (POST …/approve) or reject with a reason of
//   5–500 characters (POST …/reject); "History" → GET /reservations/{id}/history.
//   Hand over and return of an approved reservation: components/HandoverActions.jsx (US-15, Mirac).
// Tab 2 "Instructor approvals": GET /lab-approvals – the lab panel view of US-13.
// Device names come from GET /resources (US-12); if that fails, the id is shown.

const STATUS_COLORS = {
  PENDING: 'gold',
  APPROVED: 'green',
  REJECTED: 'red',
  CANCELLED: 'default',
  CHECKED_IN: 'cyan',
  COMPLETED: 'blue',
  NO_SHOW: 'volcano', // ADR-0008: approved lab reservation that was never picked up
};
const shortId = (id) => id.slice(0, 8);
const when = (r) => `${dayjs(r.startsAt).format('DD.MM.YYYY HH:mm')}–${dayjs(r.endsAt).format('HH:mm')}`;

function RequestsTab() {
  const { hasRole } = useAuth();
  const { message } = App.useApp();
  const [onlyPending, setOnlyPending] = useState(true);
  const [items, setItems] = useState([]);
  const [names, setNames] = useState({}); // resourceId → name
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState(null);
  const [reloadKey, setReloadKey] = useState(0);
  const [busyId, setBusyId] = useState(null);
  const [rejecting, setRejecting] = useState(null); // the reservation in the reject dialog
  const [reason, setReason] = useState('');
  const [history, setHistory] = useState(null); // { reservation, rows }

  // State is set only in the promise callbacks, never synchronously in the effect body.
  useEffect(() => {
    let ignore = false;
    const query = onlyPending ? '?kind=LAB&status=PENDING' : '?kind=LAB';
    Promise.all([api.get(`/reservations${query}`), api.get('/resources').catch(() => [])])
      .then(([reservations, resources]) => {
        if (ignore) return;
        setItems(reservations ?? []);
        setNames(Object.fromEntries((resources ?? []).map((r) => [r.id, r.name])));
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
  }, [onlyPending, reloadKey]);

  const reload = useCallback(() => {
    setLoading(true);
    setReloadKey((k) => k + 1);
  }, []);

  const changeFilter = (value) => {
    setLoading(true);
    setOnlyPending(value);
  };

  const approve = async (r) => {
    setBusyId(r.id);
    try {
      await api.post(`/reservations/${r.id}/approve`);
      message.success('Approved. The student gets a notification.');
    } catch (e) {
      // 409 INVALID_STATE_TRANSITION: someone else decided first or the student cancelled.
      message.error(e.message);
    } finally {
      setBusyId(null);
      reload();
    }
  };

  const openReject = (r) => {
    setReason('');
    setRejecting(r);
  };

  const trimmedReason = reason.trim();
  const reasonValid = trimmedReason.length >= 5 && trimmedReason.length <= 500;

  const confirmReject = async () => {
    const r = rejecting;
    setBusyId(r.id);
    try {
      await api.post(`/reservations/${r.id}/reject`, { reason: trimmedReason });
      message.success('Rejected. The student gets a notification with your reason.');
    } catch (e) {
      message.error(e.message);
    } finally {
      setRejecting(null);
      setBusyId(null);
      reload();
    }
  };

  const showHistory = async (r) => {
    try {
      const rows = await api.get(`/reservations/${r.id}/history`);
      setHistory({ reservation: r, rows: rows ?? [] });
    } catch (e) {
      message.error(e.message);
    }
  };

  const columns = [
    {
      title: 'Device / room',
      dataIndex: 'resourceId',
      render: (id) => names[id] ?? `Resource ${shortId(id)}`,
    },
    { title: 'Date and time', key: 'when', width: 200, render: (_, r) => when(r) },
    { title: 'Student', dataIndex: 'ownerId', width: 150, render: (id) => `Student ${shortId(id)}` },
    { title: 'Purpose', dataIndex: 'purpose', render: (p) => p ?? '–' },
    {
      title: 'Requested',
      dataIndex: 'createdAt',
      width: 140,
      render: (c) => (c ? dayjs(c).format('DD.MM.YYYY HH:mm') : '–'),
    },
    { title: 'Status', dataIndex: 'status', width: 110, render: (s) => <Tag color={STATUS_COLORS[s]}>{s}</Tag> },
    {
      title: '',
      key: 'actions',
      width: 250,
      render: (_, r) => (
        <Space size={4}>
          {r.status === 'PENDING' && (
            <>
              <Popconfirm title="Approve this request?" okText="Approve" onConfirm={() => approve(r)}>
                <Button size="small" type="primary" icon={<CheckOutlined />} loading={busyId === r.id}>
                  Approve
                </Button>
              </Popconfirm>
              <Button size="small" danger icon={<CloseOutlined />} disabled={busyId === r.id} onClick={() => openReject(r)}>
                Reject
              </Button>
            </>
          )}
          {hasRole([ROLES.RESEARCH_ASSISTANT]) && (
            <HandoverActions
              reservation={r}
              title={`${names[r.resourceId] ?? 'Resource'} · ${when(r)}`}
              onChanged={reload}
            />
          )}
          <Button size="small" icon={<HistoryOutlined />} onClick={() => showHistory(r)}>
            History
          </Button>
        </Space>
      ),
    },
  ];

  return (
    <>
      <Flex justify="space-between" align="center" wrap gap={8}>
        <Space>
          <Switch checked={onlyPending} onChange={changeFilter} />
          <span>Only pending requests</span>
        </Space>
        <Button icon={<ReloadOutlined />} onClick={reload} loading={loading}>
          Refresh
        </Button>
      </Flex>

      {error && <Alert type="error" showIcon title={error} style={{ marginTop: 16 }} />}

      <Table
        style={{ marginTop: 16 }}
        rowKey="id"
        size="small"
        loading={loading}
        columns={columns}
        dataSource={items}
        pagination={{ pageSize: 10, hideOnSinglePage: true }}
        locale={{ emptyText: onlyPending ? 'No pending requests.' : 'No lab reservations yet.' }}
      />

      <Modal
        open={rejecting !== null}
        title="Reject this request?"
        okText="Reject"
        okButtonProps={{ danger: true, disabled: !reasonValid, loading: rejecting !== null && busyId === rejecting.id }}
        cancelText="Back"
        onOk={confirmReject}
        onCancel={() => setRejecting(null)}
        destroyOnHidden
      >
        {rejecting && (
          <Typography.Paragraph>
            {names[rejecting.resourceId] ?? 'Resource'} · {when(rejecting)}. The student sees your reason in the
            notification.
          </Typography.Paragraph>
        )}
        <Input.TextArea
          value={reason}
          onChange={(e) => setReason(e.target.value)}
          maxLength={500}
          showCount
          rows={3}
          placeholder="Reason (5–500 characters), e.g. The device is booked for a course."
        />
      </Modal>

      <Modal
        open={history !== null}
        title="Status history"
        footer={null}
        onCancel={() => setHistory(null)}
        destroyOnHidden
      >
        {history && (
          <Timeline
            style={{ marginTop: 16 }}
            items={history.rows.map((h) => ({
              color: STATUS_COLORS[h.to] === 'default' ? 'gray' : STATUS_COLORS[h.to],
              content: (
                <>
                  <Typography.Text strong>{h.from ? `${h.from} → ${h.to}` : `Created as ${h.to}`}</Typography.Text>
                  <br />
                  <Typography.Text type="secondary">
                    {dayjs(h.changedAt).format('DD.MM.YYYY HH:mm')} · by {shortId(h.changedBy)}
                  </Typography.Text>
                  {h.reason && (
                    <>
                      <br />
                      {h.reason}
                    </>
                  )}
                </>
              ),
            }))}
          />
        )}
      </Modal>
    </>
  );
}

function ApprovalsTab() {
  const [activeOnly, setActiveOnly] = useState(true);
  const [items, setItems] = useState([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState(null);

  useEffect(() => {
    let ignore = false;
    api
      .get(`/lab-approvals?activeOnly=${activeOnly}`)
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
  }, [activeOnly]);

  const changeFilter = (value) => {
    setLoading(true);
    setActiveOnly(value);
  };

  const columns = [
    { title: 'Student', dataIndex: 'studentId', render: (id) => `Student ${shortId(id)}` },
    { title: 'Device category', dataIndex: 'deviceCategory' },
    { title: 'Valid until', dataIndex: 'expiresOn', width: 130, render: (d) => dayjs(d).format('DD.MM.YYYY') },
    { title: 'Instructor', dataIndex: 'instructorId', width: 150, render: (id) => shortId(id) },
    {
      title: 'Status',
      dataIndex: 'active',
      width: 100,
      render: (a) => (a ? <Tag color="green">Active</Tag> : <Tag>Expired</Tag>),
    },
  ];

  return (
    <>
      <Space>
        <Switch checked={activeOnly} onChange={changeFilter} />
        <span>Only active approvals</span>
      </Space>
      {error && <Alert type="error" showIcon title={error} style={{ marginTop: 16 }} />}
      <Table
        style={{ marginTop: 16 }}
        rowKey="id"
        size="small"
        loading={loading}
        columns={columns}
        dataSource={items}
        pagination={{ pageSize: 10, hideOnSinglePage: true }}
        locale={{ emptyText: 'No lab approvals.' }}
      />
    </>
  );
}

export default function LabRequestsPage() {
  return (
    <>
      <Typography.Title level={3} style={{ marginTop: 0 }}>
        Lab requests
      </Typography.Title>
      <Tabs
        items={[
          { key: 'requests', label: 'Reservation requests', children: <RequestsTab /> },
          { key: 'approvals', label: 'Instructor approvals', children: <ApprovalsTab /> },
        ]}
      />
    </>
  );
}
