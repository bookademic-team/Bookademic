import { ReloadOutlined } from '@ant-design/icons';
import { Alert, Button, Card, DatePicker, Flex, Form, Progress, Table, Tag, Typography } from 'antd';
import dayjs from 'dayjs';
import { useState } from 'react';
import { api } from '../api/client';

// SCR-09 Usage report – US-05 (#9, FR-M1-09, UC-7), Sıla. SECRETARY and ADMIN only.
// GET /reports/usage?from=&to= (whole days, Europe/Istanbul) returns per resource the utilisation rate,
// reservation and cancellation counts, and per office-hour schedule the slot, booked and cancelled counts.
// Utilisation = used reservation time inside the opening hours (Mon–Fri 08:00–18:00) ÷ opening time.

const SCHEDULE_TYPES = {
  OFFICE_HOUR: { label: 'Office hour', color: 'blue' },
  SUPPORT: { label: 'Support hour', color: 'geekblue' },
  TRAINING: { label: 'Training hour', color: 'orange' },
};

const DATE = 'YYYY-MM-DD';
const mondayOf = (d) => dayjs(d).startOf('day').subtract((dayjs(d).day() + 6) % 7, 'day');

export default function UsageReportPage() {
  const [form] = Form.useForm();
  const [report, setReport] = useState(null);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState(null);

  const load = async ({ from, to }) => {
    setLoading(true);
    setError(null);
    try {
      setReport(await api.get(`/reports/usage?from=${from.format(DATE)}&to=${to.format(DATE)}`));
    } catch (e) {
      setReport(null);
      setError(e.message);
    } finally {
      setLoading(false);
    }
  };

  // E2E-05-02: a start date after the end date is stopped here, and no report is loaded.
  const endNotBeforeStart = ({ getFieldValue }) => ({
    validator(_, to) {
      const from = getFieldValue('from');
      if (!from || !to || !to.isBefore(from, 'day')) return Promise.resolve();
      return Promise.reject(new Error('The end date must not be before the start date.'));
    },
  });

  const resourceColumns = [
    { title: 'Resource', dataIndex: 'name', sorter: (a, b) => a.name.localeCompare(b.name) },
    {
      title: 'Utilisation',
      dataIndex: 'utilisationRate',
      width: 220,
      sorter: (a, b) => a.utilisationRate - b.utilisationRate,
      defaultSortOrder: 'descend',
      render: (rate) => <Progress percent={Math.round(rate * 1000) / 10} size="small" />,
    },
    { title: 'Reservations', dataIndex: 'reservationCount', width: 130, align: 'right', sorter: (a, b) => a.reservationCount - b.reservationCount },
    { title: 'Cancellations', dataIndex: 'cancellationCount', width: 130, align: 'right', sorter: (a, b) => a.cancellationCount - b.cancellationCount },
  ];

  const officeHourColumns = [
    { title: 'Host', dataIndex: 'hostName', sorter: (a, b) => a.hostName.localeCompare(b.hostName) },
    {
      title: 'Type',
      dataIndex: 'type',
      width: 160,
      render: (t) => {
        const type = SCHEDULE_TYPES[t] ?? { label: t, color: 'default' };
        return <Tag color={type.color}>{type.label}</Tag>;
      },
    },
    { title: 'Slots', dataIndex: 'slotCount', width: 100, align: 'right' },
    { title: 'Booked', dataIndex: 'bookedCount', width: 100, align: 'right' },
    { title: 'Cancelled', dataIndex: 'cancelledCount', width: 110, align: 'right' },
  ];

  return (
    <>
      <Typography.Title level={3}>Usage report</Typography.Title>
      <Typography.Paragraph type="secondary">
        Lab resources and office hours in the selected days. Utilisation is the used reservation time within the
        opening hours (Monday to Friday, 08:00–18:00).
      </Typography.Paragraph>

      <Form
        form={form}
        layout="inline"
        initialValues={{ from: mondayOf(dayjs()), to: mondayOf(dayjs()).add(4, 'day') }}
        onFinish={load}
        onValuesChange={() => setReport(null)}
        style={{ marginBottom: 16, rowGap: 8 }}
      >
        <Form.Item label="From" name="from" rules={[{ required: true, message: 'Select a start date.' }]}>
          <DatePicker format="DD.MM.YYYY" allowClear={false} />
        </Form.Item>
        <Form.Item
          label="To"
          name="to"
          dependencies={['from']}
          rules={[{ required: true, message: 'Select an end date.' }, endNotBeforeStart]}
        >
          <DatePicker format="DD.MM.YYYY" allowClear={false} />
        </Form.Item>
        <Form.Item>
          <Button type="primary" htmlType="submit" icon={<ReloadOutlined />} loading={loading}>
            Show report
          </Button>
        </Form.Item>
      </Form>

      {error && <Alert type="error" showIcon title={error} style={{ marginBottom: 16 }} />}

      {report && (
        <Flex vertical gap={16}>
          <Card title="Lab resources" size="small">
            <Table
              rowKey="resourceId"
              size="small"
              columns={resourceColumns}
              dataSource={report.resources}
              pagination={{ pageSize: 10, hideOnSinglePage: true }}
              locale={{ emptyText: 'No lab resources.' }}
            />
          </Card>
          <Card title="Office hours" size="small">
            <Table
              rowKey="scheduleId"
              size="small"
              columns={officeHourColumns}
              dataSource={report.officeHours}
              pagination={{ pageSize: 10, hideOnSinglePage: true }}
              locale={{ emptyText: 'No office hours in this period.' }}
            />
          </Card>
        </Flex>
      )}
    </>
  );
}
