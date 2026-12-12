import { ReloadOutlined, SearchOutlined } from '@ant-design/icons';
import { Alert, Button, Card, DatePicker, Flex, Form, Input, Select, Table, Tag, Typography } from 'antd';
import dayjs from 'dayjs';
import { useCallback, useEffect, useState } from 'react';
import { api } from '../api/client';

// SCR-03 Lab catalog – US-12 (#16), Sıla. STUDENT.
// GET /resources?type&category&availableFrom&availableTo – filters combine with AND; with an interval only the
// resources free for the whole interval are listed (FR-M3-03). No match → empty list.

const TYPE_OPTIONS = [
  { value: 'DEVICE', label: 'Device' },
  { value: 'ROOM', label: 'Room' },
];
const STATUS_COLORS = { AVAILABLE: 'green', MAINTENANCE: 'orange' };

const COLUMNS = [
  { title: 'Name', dataIndex: 'name' },
  { title: 'Type', dataIndex: 'type', width: 100, render: (t) => (t === 'ROOM' ? 'Room' : 'Device') },
  { title: 'Category', dataIndex: 'category', width: 180 },
  { title: 'Location', dataIndex: 'location', width: 200 },
  { title: 'Status', dataIndex: 'status', width: 130, render: (s) => <Tag color={STATUS_COLORS[s]}>{s}</Tag> },
];

// Builds the query string from the form; empty fields are left out.
function toQuery({ type, category, interval }) {
  const params = new URLSearchParams();
  if (type) params.set('type', type);
  if (category?.trim()) params.set('category', category.trim());
  if (interval?.[0] && interval?.[1]) {
    params.set('availableFrom', interval[0].toISOString());
    params.set('availableTo', interval[1].toISOString());
  }
  const query = params.toString();
  return query ? `?${query}` : '';
}

export default function LabCatalogPage() {
  const [form] = Form.useForm();
  const [filters, setFilters] = useState({});
  const [items, setItems] = useState([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState(null);
  const [reloadKey, setReloadKey] = useState(0);

  // State is set only in the promise callbacks, never synchronously in the effect body.
  useEffect(() => {
    let ignore = false;
    api
      .get(`/resources${toQuery(filters)}`)
      .then((data) => {
        if (ignore) return;
        setItems(data ?? []);
        setError(null);
      })
      .catch((e) => {
        if (ignore) return;
        setItems([]);
        setError(e.message);
      })
      .finally(() => {
        if (!ignore) setLoading(false);
      });
    return () => {
      ignore = true;
    };
  }, [filters, reloadKey]);

  const search = (values) => {
    setLoading(true);
    setFilters(values);
  };

  const clear = () => {
    form.resetFields();
    setLoading(true);
    setFilters({});
  };

  const reload = useCallback(() => {
    setLoading(true);
    setReloadKey((k) => k + 1);
  }, []);

  const hasInterval = Boolean(filters.interval?.[0] && filters.interval?.[1]);

  return (
    <>
      <Flex justify="space-between" align="center" wrap gap={8}>
        <Typography.Title level={3} style={{ margin: 0 }}>
          Lab catalog
        </Typography.Title>
        <Button icon={<ReloadOutlined />} onClick={reload} loading={loading}>
          Refresh
        </Button>
      </Flex>

      <Card style={{ marginTop: 16 }}>
        <Form form={form} layout="inline" onFinish={search} style={{ rowGap: 12 }}>
          <Form.Item name="type" label="Type">
            <Select allowClear placeholder="Any" options={TYPE_OPTIONS} style={{ width: 120 }} />
          </Form.Item>
          <Form.Item name="category" label="Category">
            <Input allowClear placeholder="e.g. Oscilloscope" maxLength={60} style={{ width: 180 }} />
          </Form.Item>
          <Form.Item name="interval" label="Free between">
            <DatePicker.RangePicker
              showTime={{ format: 'HH:mm', minuteStep: 15 }}
              format="DD.MM.YYYY HH:mm"
              disabledDate={(d) => d && d.isBefore(dayjs(), 'day')}
            />
          </Form.Item>
          <Form.Item>
            <Flex gap={8}>
              <Button type="primary" htmlType="submit" icon={<SearchOutlined />}>
                Search
              </Button>
              <Button onClick={clear}>Clear</Button>
            </Flex>
          </Form.Item>
        </Form>
      </Card>

      {error && <Alert type="error" showIcon title={error} style={{ marginTop: 16 }} />}

      <Table
        style={{ marginTop: 16 }}
        rowKey="id"
        size="small"
        loading={loading}
        columns={COLUMNS}
        dataSource={items}
        pagination={{ pageSize: 20, hideOnSinglePage: true }}
        locale={{
          emptyText: hasInterval
            ? 'No resource matches these filters and is free for the whole interval.'
            : 'No resource matches these filters.',
        }}
      />
    </>
  );
}
