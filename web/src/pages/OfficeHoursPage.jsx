import { useCallback, useEffect, useMemo, useState } from 'react';
import {
  Alert, Button, Col, Drawer, Form, Input, InputNumber, Row, Segmented, Space, Spin, Tag, TimePicker, Typography,
} from 'antd';
import { ClockCircleOutlined, EnvironmentOutlined, ExperimentOutlined, PlusOutlined } from '@ant-design/icons';
import { api } from '../api/client';
import { useAuth } from '../auth/AuthContext';
import { ROLES } from '../auth/roles';
import '../theme/office-hours.css';

// SCR-03 Office Hours Management – US-17 (#21). POST /office-hours, GET /office-hours?hostId=
// The host sees the week at a glance; a new weekly hour is added in a side panel ("Add weekly hour").
const TYPES_BY_ROLE = {
  [ROLES.INSTRUCTOR]: ['OFFICE_HOUR'],
  [ROLES.RESEARCH_ASSISTANT]: ['SUPPORT', 'TRAINING'],
};
const TYPE_LABELS = { OFFICE_HOUR: 'Office hour', SUPPORT: 'Support hour', TRAINING: 'Training hour' };
const TYPE_COLORS = { OFFICE_HOUR: 'blue', SUPPORT: 'green', TRAINING: 'purple' };
const DAYS = ['MONDAY', 'TUESDAY', 'WEDNESDAY', 'THURSDAY', 'FRIDAY', 'SATURDAY', 'SUNDAY'];
const WEEKEND = ['SATURDAY', 'SUNDAY'];
const dayLabel = (d) => d.charAt(0) + d.slice(1).toLowerCase();
const shortDay = (d) => dayLabel(d).slice(0, 3);
const TIME_FORMAT = 'HH:mm';
const toMinutes = (hhmm) => { const [h, m] = hhmm.split(':').map(Number); return h * 60 + m; };
const slotCount = (s) => Math.floor((toMinutes(s.endTime) - toMinutes(s.startTime)) / s.slotMinutes);

// Same rule as the backend SlotGenerator: whole slots only, a shorter remainder is not used.
function previewSlots(start, end, slotMinutes) {
  if (!start || !end || !slotMinutes || !end.isAfter(start)) return [];
  const slots = [];
  for (let s = start; !s.add(slotMinutes, 'minute').isAfter(end); s = s.add(slotMinutes, 'minute')) {
    slots.push(`${s.format(TIME_FORMAT)}–${s.add(slotMinutes, 'minute').format(TIME_FORMAT)}`);
  }
  return slots;
}

function HourBlock({ s }) {
  return (
    <div className={`oh-block oh-${s.type.toLowerCase()}${s.active ? '' : ' oh-inactive'}`}>
      <div className="oh-block-time">{s.startTime}–{s.endTime}</div>
      <Tag color={TYPE_COLORS[s.type]}>{TYPE_LABELS[s.type]}</Tag>
      <div className="oh-block-meta"><ClockCircleOutlined /> {s.slotMinutes} min · {slotCount(s)} slots</div>
      <div className="oh-block-meta"><EnvironmentOutlined /> {s.location}</div>
      {s.deviceCategory && <div className="oh-block-meta"><ExperimentOutlined /> {s.deviceCategory}</div>}
      {!s.active && <div className="oh-block-meta">Not active</div>}
    </div>
  );
}

export default function OfficeHoursPage() {
  const { user } = useAuth();
  const allowedTypes = useMemo(() => TYPES_BY_ROLE[user?.role] ?? [], [user]);
  const [form] = Form.useForm();
  const [schedules, setSchedules] = useState([]);
  const [loading, setLoading] = useState(false);
  const [saving, setSaving] = useState(false);
  const [open, setOpen] = useState(false);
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
    void load(); // load shows its own error
  }, [load]);

  const openForm = (day) => {
    setError(null);
    form.resetFields();
    if (day) form.setFieldsValue({ dayOfWeek: day });
    setOpen(true);
  };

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
      setOpen(false);
      await load();
    } catch (e) {
      setError(e.message); // SCHEDULE_OVERLAP etc. are mapped in api/client.js; shown inside the panel
    } finally {
      setSaving(false);
    }
  };

  // Weekdays always; Saturday/Sunday only when the host has an hour there.
  const days = DAYS.filter((d) => !WEEKEND.includes(d) || schedules.some((s) => s.dayOfWeek === d));
  const byDay = (d) => schedules.filter((s) => s.dayOfWeek === d).sort((a, b) => a.startTime.localeCompare(b.startTime));
  const active = schedules.filter((s) => s.active);
  const weeklySlots = active.reduce((n, s) => n + slotCount(s), 0);

  return (
    <>
      <div className="page-head">
        <div>
          <Typography.Title level={3}>My office hours</Typography.Title>
          <Typography.Text type="secondary">
            {active.length
              ? `${active.length} weekly ${active.length === 1 ? 'hour' : 'hours'} · ${weeklySlots} bookable slots every week`
              : 'Students can book you only in the hours you add here.'}
          </Typography.Text>
        </div>
        <Button type="primary" icon={<PlusOutlined />} onClick={() => openForm()}>Add weekly hour</Button>
      </div>

      {success && <Alert type="success" title={success} showIcon closable onClose={() => setSuccess(null)} style={{ marginBottom: 16 }} />}
      {error && !open && <Alert type="error" title={error} showIcon closable onClose={() => setError(null)} style={{ marginBottom: 16 }} />}

      <Spin spinning={loading}>
        <div className="oh-week" style={{ '--oh-days': days.length }}>
          {days.map((d) => {
            const list = byDay(d);
            return (
              <section key={d} className="oh-day" aria-label={dayLabel(d)}>
                <header className="oh-day-head">
                  <span>{shortDay(d)}</span>
                  <Button type="text" size="small" icon={<PlusOutlined />} aria-label={`Add an hour on ${dayLabel(d)}`} onClick={() => openForm(d)} />
                </header>
                <div className="oh-day-body">
                  {list.length ? list.map((s) => <HourBlock key={s.id} s={s} />) : <div className="oh-empty">No hours</div>}
                </div>
              </section>
            );
          })}
        </div>
      </Spin>

      <Drawer
        title="Add weekly hour"
        open={open}
        onClose={() => setOpen(false)}
        size={440}
        footer={(
          <Space style={{ width: '100%', justifyContent: 'space-between' }}>
            <Typography.Text type="secondary">
              {preview.length ? `${preview.length} slots per week` : 'Choose a time range longer than one slot.'}
            </Typography.Text>
            <Space>
              <Button onClick={() => setOpen(false)}>Close</Button>
              <Button type="primary" loading={saving} disabled={preview.length === 0} onClick={() => form.submit()}>Save</Button>
            </Space>
          </Space>
        )}
      >
        {error && <Alert type="error" title={error} showIcon style={{ marginBottom: 16 }} />}
        <Form
          form={form}
          layout="vertical"
          onFinish={onFinish}
          requiredMark={false}
          initialValues={{ type: allowedTypes[0], dayOfWeek: 'MONDAY', slotMinutes: 20 }}
        >
          {allowedTypes.length > 1 && (
            <Form.Item name="type" label="Type" rules={[{ required: true }]}>
              <Segmented block options={allowedTypes.map((t) => ({ value: t, label: TYPE_LABELS[t] }))} />
            </Form.Item>
          )}
          {allowedTypes.length === 1 && <Form.Item name="type" hidden><Input /></Form.Item>}
          <Form.Item name="dayOfWeek" label="Day" rules={[{ required: true }]}>
            <Segmented block options={DAYS.map((d) => ({ value: d, label: shortDay(d) }))} />
          </Form.Item>
          <Row gutter={12}>
            <Col span={8}>
              <Form.Item name="startTime" label="Start" rules={[{ required: true, message: 'Choose a start time' }]}>
                <TimePicker format={TIME_FORMAT} minuteStep={5} needConfirm={false} style={{ width: '100%' }} />
              </Form.Item>
            </Col>
            <Col span={8}>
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
                <TimePicker format={TIME_FORMAT} minuteStep={5} needConfirm={false} style={{ width: '100%' }} />
              </Form.Item>
            </Col>
            <Col span={8}>
              <Form.Item name="slotMinutes" label="Slot (minutes)" rules={[{ required: true }]}>
                <InputNumber min={10} max={120} step={5} style={{ width: '100%' }} />
              </Form.Item>
            </Col>
          </Row>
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
          {preview.length > 0 && (
            <div className="oh-preview">
              <Typography.Text type="secondary">Students will see these slots every week:</Typography.Text>
              <Space size={[4, 4]} wrap style={{ marginTop: 8 }}>
                {preview.map((s) => <Tag key={s}>{s}</Tag>)}
              </Space>
            </div>
          )}
        </Form>
      </Drawer>
    </>
  );
}
