import { useCallback, useEffect, useMemo, useState } from 'react';
import { Link } from 'react-router-dom';
import {
  Alert, Button, Card, Col, DatePicker, Empty, Form, Input, Radio, Result, Row, Select, Space, Spin, Table, Tag,
  Typography,
} from 'antd';
import dayjs from 'dayjs';
import { api } from '../api/client';

// SCR-04 Book Appointment – US-18 (#22).
// GET /office-hours?type= → GET /office-hours/{scheduleId}/slots → POST /appointments; GET /appointments/my
const TYPE_LABELS = { OFFICE_HOUR: 'Office hour', SUPPORT: 'Support hour', TRAINING: 'Training hour' };
const TYPE_COLORS = { OFFICE_HOUR: 'blue', SUPPORT: 'green', TRAINING: 'purple' };
const STATUS_COLORS = { APPROVED: 'green', CANCELLED: 'default', COMPLETED: 'blue', PENDING: 'gold' };
const DAYS = ['SUNDAY', 'MONDAY', 'TUESDAY', 'WEDNESDAY', 'THURSDAY', 'FRIDAY', 'SATURDAY']; // dayjs().day() order
const dayLabel = (d) => d.charAt(0) + d.slice(1).toLowerCase();
const TOPIC_MIN = 10;
const TOPIC_MAX = 500;
const time = (iso) => dayjs(iso).format('HH:mm');
const dateTime = (iso) => dayjs(iso).format('DD MMM YYYY, HH:mm');

// The booking-specific text for INVALID_INTERVAL (the shared one in api/client.js is about start/end times).
const bookingMessage = (e) => (e.code === 'INVALID_INTERVAL'
  ? 'This time has already started. Please choose another time.'
  : e.message);

export default function BookAppointmentPage() {
  const [form] = Form.useForm();
  const [type, setType] = useState('OFFICE_HOUR');
  const [schedules, setSchedules] = useState([]);
  const [scheduleId, setScheduleId] = useState(null);
  const [date, setDate] = useState(null);
  const [slots, setSlots] = useState([]);
  const [slotsLoading, setSlotsLoading] = useState(false);
  const [mine, setMine] = useState([]);
  const [mineLoading, setMineLoading] = useState(false);
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState(null);
  const [booked, setBooked] = useState(null);

  const schedule = useMemo(() => schedules.find((s) => s.id === scheduleId), [schedules, scheduleId]);

  const loadSchedules = useCallback(async () => {
    try {
      setSchedules(await api.get(`/office-hours?type=${type}`));
    } catch (e) {
      setError(e.message);
    }
  }, [type]);

  const loadSlots = useCallback(async () => {
    if (!scheduleId || !date) return;
    setSlotsLoading(true);
    try {
      const from = date.startOf('day').toISOString();
      const to = date.add(1, 'day').startOf('day').toISOString();
      setSlots(await api.get(
        `/office-hours/${scheduleId}/slots?from=${encodeURIComponent(from)}&to=${encodeURIComponent(to)}&onlyAvailable=false`,
      ));
    } catch (e) {
      setError(e.message);
    } finally {
      setSlotsLoading(false);
    }
  }, [scheduleId, date]);

  const loadMine = useCallback(async () => {
    setMineLoading(true);
    try {
      setMine(await api.get('/appointments/my'));
    } catch (e) {
      setError(e.message);
    } finally {
      setMineLoading(false);
    }
  }, []);

  useEffect(() => {
    // eslint-disable-next-line react-hooks/set-state-in-effect -- load the schedules of the chosen type
    loadSchedules();
  }, [loadSchedules]);

  useEffect(() => {
    // eslint-disable-next-line react-hooks/set-state-in-effect -- load the slots of the chosen day
    loadSlots();
  }, [loadSlots]);

  useEffect(() => {
    // eslint-disable-next-line react-hooks/set-state-in-effect -- load my appointments once
    loadMine();
  }, [loadMine]);

  const chooseType = (value) => {
    setType(value);
    setScheduleId(null);
    setDate(null);
    setSlots([]);
    form.resetFields(['slotId']);
  };

  const chooseSchedule = (id) => {
    setScheduleId(id);
    setDate(null);
    setSlots([]);
    form.resetFields(['slotId']);
  };

  const chooseDate = (d) => {
    setDate(d);
    setSlots([]);
    form.resetFields(['slotId']);
  };

  // Only today or later, and only the weekday of the chosen schedule.
  const disabledDate = (d) => d.isBefore(dayjs(), 'day') || !schedule || DAYS[d.day()] !== schedule.dayOfWeek;

  const onFinish = async (values) => {
    setError(null);
    if (!values.slotId) {
      setError('Choose an hour, a date and a free time.');
      return;
    }
    setSaving(true);
    try {
      const appointment = await api.post('/appointments', { slotId: values.slotId, topic: values.topic.trim() });
      setBooked(appointment);
      form.resetFields(['slotId', 'topic']);
      loadSlots();
      loadMine();
    } catch (e) {
      setError(bookingMessage(e)); // SLOT_UNAVAILABLE, DAILY_APPOINTMENT_LIMIT … are mapped in api/client.js
      if (e.code === 'SLOT_UNAVAILABLE' || e.code === 'INVALID_INTERVAL') {
        form.resetFields(['slotId']);
        loadSlots(); // refresh the list
      }
    } finally {
      setSaving(false);
    }
  };

  const scheduleOptions = schedules.map((s) => ({
    value: s.id,
    label: `${dayLabel(s.dayOfWeek)} ${s.startTime}–${s.endTime} · ${s.location}${s.deviceCategory ? ` · ${s.deviceCategory}` : ''}`,
  }));

  const columns = [
    { title: 'When', dataIndex: 'startsAt', render: (v, r) => `${dateTime(v)}–${time(r.endsAt)}` },
    { title: 'Type', dataIndex: 'scheduleType', render: (t) => <Tag color={TYPE_COLORS[t]}>{TYPE_LABELS[t]}</Tag> },
    { title: 'Location', dataIndex: 'location' },
    { title: 'Topic', dataIndex: 'topic', ellipsis: true },
    { title: 'Status', dataIndex: 'status', render: (s) => <Tag color={STATUS_COLORS[s]}>{s}</Tag> },
  ];

  if (booked) {
    return (
      <Result
        status="success"
        title="Appointment booked"
        subTitle={`${dateTime(booked.startsAt)}–${time(booked.endsAt)} · ${booked.location} · ${TYPE_LABELS[booked.scheduleType]}`}
        extra={[
          <Button type="primary" key="mine"><Link to="/my-reservations">Go to my appointments</Link></Button>,
          <Button key="again" onClick={() => setBooked(null)}>Book another</Button>,
        ]}
      >
        <Typography.Paragraph><strong>Topic:</strong> {booked.topic}</Typography.Paragraph>
      </Result>
    );
  }

  return (
    <>
      <Typography.Title level={3}>Book appointment</Typography.Title>
      <Row gutter={[24, 24]}>
        <Col xs={24} lg={11}>
          <Card title="New appointment">
            {error && <Alert type="error" title={error} showIcon closable onClose={() => setError(null)} style={{ marginBottom: 16 }} />}
            <Form form={form} layout="vertical" onFinish={onFinish}>
              <Form.Item label="Type">
                <Radio.Group
                  value={type}
                  onChange={(e) => chooseType(e.target.value)}
                  optionType="button"
                  options={[
                    { value: 'OFFICE_HOUR', label: TYPE_LABELS.OFFICE_HOUR },
                    { value: 'SUPPORT', label: TYPE_LABELS.SUPPORT },
                    { value: 'TRAINING', label: TYPE_LABELS.TRAINING },
                  ]}
                />
              </Form.Item>
              <Form.Item label="Office hour" required>
                <Select
                  value={scheduleId}
                  onChange={chooseSchedule}
                  options={scheduleOptions}
                  placeholder="Choose a weekly hour"
                  notFoundContent="No hours are defined yet."
                />
              </Form.Item>
              <Form.Item label="Date" required>
                <DatePicker value={date} onChange={chooseDate} disabled={!schedule} disabledDate={disabledDate} format="DD MMM YYYY" />
              </Form.Item>
              <Form.Item label="Time" required>
                {!date ? (
                  <Typography.Text type="secondary">Choose an hour and a date first.</Typography.Text>
                ) : slotsLoading ? (
                  <Spin />
                ) : slots.length === 0 ? (
                  <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description="No slots on this day." />
                ) : (
                  <Form.Item name="slotId" noStyle rules={[{ required: true, message: 'Choose a free time' }]}>
                    <Radio.Group optionType="button">
                      <Space size={[4, 4]} wrap>
                        {slots.map((s) => (
                          <Radio.Button key={s.id} value={s.id} disabled={!s.available}>
                            {time(s.startsAt)}–{time(s.endsAt)}{!s.available && ' · Taken'}
                          </Radio.Button>
                        ))}
                      </Space>
                    </Radio.Group>
                  </Form.Item>
                )}
              </Form.Item>
              <Form.Item
                name="topic"
                label="Topic"
                rules={[
                  { required: true, whitespace: true, message: 'Please write your topic.' },
                  {
                    validator: (_, v) => (!v || v.trim().length >= TOPIC_MIN
                      ? Promise.resolve()
                      : Promise.reject(new Error(`The topic must be at least ${TOPIC_MIN} characters.`))),
                  },
                ]}
              >
                <Input.TextArea
                  rows={4}
                  showCount
                  maxLength={TOPIC_MAX}
                  placeholder="e.g. I need an oscilloscope for my project and would like to discuss the measurement setup."
                />
              </Form.Item>
              <Button type="primary" htmlType="submit" loading={saving}>
                Book appointment
              </Button>
            </Form>
          </Card>
        </Col>
        <Col xs={24} lg={13}>
          <Card title="My appointments">
            <Table
              rowKey="id"
              size="small"
              loading={mineLoading}
              columns={columns}
              dataSource={mine}
              pagination={false}
              locale={{ emptyText: 'You have no appointments yet.' }}
            />
          </Card>
        </Col>
      </Row>
    </>
  );
}
