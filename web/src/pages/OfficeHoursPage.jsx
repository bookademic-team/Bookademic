import { useCallback, useEffect, useMemo, useState } from 'react';
import {
  Alert, Button, Card, Col, Form, Input, InputNumber, Row, Select, Space, Table, Tag, TimePicker, Typography,
} from 'antd';
import { api } from '../api/client';
import { useAuth } from '../auth/AuthContext';
import { ROLES } from '../auth/roles';

// SCR-03 Office Hours Management – US-17 (#21). POST /office-hours, GET /office-hours?hostId=
const TYPES_BY_ROLE = {
  [ROLES.INSTRUCTOR]: ['OFFICE_HOUR'],
  [ROLES.RESEARCH_ASSISTANT]: ['SUPPORT', 'TRAINING'],
};
const TYPE_LABELS = { OFFICE_HOUR: 'Office hour', SUPPORT: 'Support hour', TRAINING: 'Training hour' };
const TYPE_COLORS = { OFFICE_HOUR: 'blue', SUPPORT: 'green', TRAINING: 'purple' };
const DAYS = ['MONDAY', 'TUESDAY', 'WEDNESDAY', 'THURSDAY', 'FRIDAY', 'SATURDAY', 'SUNDAY'];
const dayLabel = (d) => d.charAt(0) + d.slice(1).toLowerCase();
const TIME_FORMAT = 'HH:mm';

// Same rule as the backend SlotGenerator: whole slots only, a shorter remainder is not used.
function previewSlots(start, end, slotMinutes) {
  if (!start || !end || !slotMinutes || !end.isAfter(start)) return [];
  const slots = [];
  for (let s = start; !s.add(slotMinutes, 'minute').isAfter(end); s = s.add(slotMinutes, 'minute')) {
    slots.push(`${s.format(TIME_FORMAT)}–${s.add(slotMinutes, 'minute').format(TIME_FORMAT)}`);
  }
  return slots;
}

export default function OfficeHoursPage() {
  const { user } = useAuth();
  const allowedTypes = useMemo(() => TYPES_BY_ROLE[user?.role] ?? [], [user]);
  const [form] = Form.useForm();
  const [schedules, setSchedules] = useState([]);
  const [loading, setLoading] = useState(false);
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState(null);
  const [success, setSuccess] = useState(null);

  const type = Form.useWatch('type', form);
  const start = Form.useWatch('startTime', form);
  const end = Form.useWatch('endTime', form);
  const slotMinutes = Form.useWatch('slotMinutes', form);
  const preview = previewSlots(start, end, slotMinutes);

  const load = useCallback(async () => {
    if (!user) return;
    setLoading(true);
    try {
      setSchedules(await api.get(`/office-hours?hostId=${encodeURIComponent(user.id)}`));
    } catch (e) {
      setError(e.message);
    } finally {
      setLoading(false);
    }
  }, [user]);

  useEffect(() => {
    // eslint-disable-next-line react-hooks/set-state-in-effect -- load the host's schedules once
    load();
  }, [load]);

  const onFinish = async (values) => {
    setError(null);
    setSuccess(null);
    setSaving(true);
    try {
      await api.post('/office-hours', {
        type: values.type,
        dayOfWeek: values.dayOfWeek,
        startTime: values.startTime.format(TIME_FORMAT),
        endTime: values.endTime.format(TIME_FORMAT),
        slotMinutes: values.slotMinutes,
        location: values.location.trim(),
        deviceCategory: values.type === 'TRAINING' ? values.deviceCategory.trim() : undefined,
      });
      setSuccess(`${TYPE_LABELS[values.type]} saved. ${preview.length} slots per week were generated.`);
      form.resetFields(['startTime', 'endTime', 'location', 'deviceCategory']);
      load();
    } catch (e) {
      setError(e.message); // SCHEDULE_OVERLAP etc. are mapped in api/client.js
    } finally {
      setSaving(false);
    }
  };

  const columns = [
    { title: 'Type', dataIndex: 'type', render: (t) => <Tag color={TYPE_COLORS[t]}>{TYPE_LABELS[t]}</Tag> },
    { title: 'Day', dataIndex: 'dayOfWeek', render: dayLabel },
    { title: 'Time', key: 'time', render: (_, r) => `${r.startTime}–${r.endTime}` },
    { title: 'Slot', dataIndex: 'slotMinutes', render: (m) => `${m} min` },
    { title: 'Location', dataIndex: 'location' },
    { title: 'Device category', dataIndex: 'deviceCategory', render: (c) => c ?? '–' },
  ];

  return (
    <>
      <Typography.Title level={3}>My office hours</Typography.Title>
      <Row gutter={[24, 24]}>
        <Col xs={24} lg={10}>
          <Card title="Define a weekly hour">
            {error && <Alert type="error" title={error} showIcon closable onClose={() => setError(null)} style={{ marginBottom: 16 }} />}
            {success && <Alert type="success" title={success} showIcon closable onClose={() => setSuccess(null)} style={{ marginBottom: 16 }} />}
            <Form
              form={form}
              layout="vertical"
              onFinish={onFinish}
              initialValues={{ type: allowedTypes[0], dayOfWeek: 'MONDAY', slotMinutes: 20 }}
            >
              <Form.Item name="type" label="Type" rules={[{ required: true }]}>
                <Select options={allowedTypes.map((t) => ({ value: t, label: TYPE_LABELS[t] }))} />
              </Form.Item>
              <Form.Item name="dayOfWeek" label="Day" rules={[{ required: true }]}>
                <Select options={DAYS.map((d) => ({ value: d, label: dayLabel(d) }))} />
              </Form.Item>
              <Space size="middle" wrap>
                <Form.Item name="startTime" label="Start" rules={[{ required: true, message: 'Choose a start time' }]}>
                  <TimePicker format={TIME_FORMAT} minuteStep={5} needConfirm={false} />
                </Form.Item>
                <Form.Item
                  name="endTime"
                  label="End"
                  dependencies={['startTime']}
                  rules={[
                    { required: true, message: 'Choose an end time' },
                    ({ getFieldValue }) => ({
                      validator: (_, v) => (!v || !getFieldValue('startTime') || v.isAfter(getFieldValue('startTime'))
                        ? Promise.resolve()
                        : Promise.reject(new Error('The end time must be after the start time.'))),
                    }),
                  ]}
                >
                  <TimePicker format={TIME_FORMAT} minuteStep={5} needConfirm={false} />
                </Form.Item>
                <Form.Item name="slotMinutes" label="Slot (minutes)" rules={[{ required: true }]}>
                  <InputNumber min={10} max={120} step={5} />
                </Form.Item>
              </Space>
              <Form.Item name="location" label="Location" rules={[{ required: true, whitespace: true, max: 120 }]}>
                <Input placeholder="e.g. B-204 Electronics Lab" />
              </Form.Item>
              {type === 'TRAINING' && (
                <Form.Item
                  name="deviceCategory"
                  label="Device category"
                  rules={[{ required: true, whitespace: true, message: 'Device category is required for training hours', max: 60 }]}
                >
                  <Input placeholder="e.g. Oscilloscope" />
                </Form.Item>
              )}
              <Form.Item label={`Preview: ${preview.length} slots per week`}>
                {preview.length > 0 ? (
                  <Space size={[4, 4]} wrap>
                    {preview.map((s) => <Tag key={s}>{s}</Tag>)}
                  </Space>
                ) : (
                  <Typography.Text type="secondary">Choose a time range longer than one slot.</Typography.Text>
                )}
              </Form.Item>
              <Button type="primary" htmlType="submit" loading={saving} disabled={preview.length === 0}>
                Save
              </Button>
            </Form>
          </Card>
        </Col>
        <Col xs={24} lg={14}>
          <Card title="Defined hours">
            <Table
              rowKey="id"
              size="small"
              loading={loading}
              columns={columns}
              dataSource={schedules}
              pagination={false}
              locale={{ emptyText: 'You have not defined any hours yet.' }}
            />
          </Card>
        </Col>
      </Row>
    </>
  );
}
