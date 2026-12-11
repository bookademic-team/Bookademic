import { ReloadOutlined } from '@ant-design/icons';
import { Alert, Badge, Button, Empty, Flex, Segmented, Table, Tag, Typography } from 'antd';
import dayjs from 'dayjs';
import { useCallback, useEffect, useState } from 'react';
import { api } from '../api/client';

// CMP-01 Notification center – US-04 (#8), every signed-in role.
// GET /notifications?unreadOnly= returns only the caller's notifications, newest first (FR-M1-08).

const TYPE_LABELS = {
  RESERVATION_APPROVED: { label: 'Approved', color: 'green' },
  RESERVATION_REJECTED: { label: 'Rejected', color: 'red' },
  RESERVATION_CANCELLED: { label: 'Cancelled', color: 'orange' },
  OFFICE_HOUR_CANCELLED: { label: 'Office hour cancelled', color: 'orange' },
  APPOINTMENT_REDIRECTED: { label: 'Redirected', color: 'blue' },
  TRAINING_GRANTED: { label: 'Training granted', color: 'purple' },
};

const COLUMNS = [
  {
    title: '',
    dataIndex: 'read',
    width: 24,
    render: (read) => (read ? null : <Badge status="processing" title="Unread" />),
  },
  {
    title: 'Type',
    dataIndex: 'type',
    width: 190,
    render: (value) => {
      const type = TYPE_LABELS[value] ?? { label: value, color: 'default' };
      return <Tag color={type.color}>{type.label}</Tag>;
    },
  },
  {
    title: 'Message',
    dataIndex: 'message',
    render: (text, n) => <Typography.Text strong={!n.read}>{text}</Typography.Text>,
  },
  {
    title: 'Date',
    dataIndex: 'createdAt',
    width: 150,
    render: (value) => dayjs(value).format('DD.MM.YYYY HH:mm'),
  },
];

export default function NotificationsPage() {
  const [filter, setFilter] = useState('all');
  const [items, setItems] = useState([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState(null);
  const [reloadKey, setReloadKey] = useState(0);

  // State is set only in the promise callbacks, never synchronously in the effect body.
  useEffect(() => {
    let ignore = false;
    api
      .get(`/notifications?unreadOnly=${filter === 'unread'}`)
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
  }, [filter, reloadKey]);

  const reload = useCallback(() => {
    setLoading(true);
    setReloadKey((k) => k + 1);
  }, []);

  const changeFilter = (value) => {
    setLoading(true);
    setFilter(value);
  };

  return (
    <>
      <Flex justify="space-between" align="center" wrap gap={8}>
        <Typography.Title level={3} style={{ margin: 0 }}>
          Notifications
        </Typography.Title>
        <Flex gap={8}>
          <Segmented
            value={filter}
            onChange={changeFilter}
            options={[
              { value: 'all', label: 'All' },
              { value: 'unread', label: 'Unread' },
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
        loading={loading}
        dataSource={items}
        columns={COLUMNS}
        pagination={{ pageSize: 20, hideOnSinglePage: true }}
        locale={{ emptyText: <Empty description="You have no notifications." /> }}
      />
    </>
  );
}
