import { useEffect, useState } from 'react';
import { Alert, Button, Card, DatePicker, Form, Input, Popconfirm, Select, Typography } from 'antd';
import dayjs from 'dayjs';
import { api } from '../api/client';

// SCR-09 Secretary & Admin Management – US-20 (#24): cancel one day of an office, support or training hour.
// GET /office-hours → choose a schedule; POST /office-hours/{scheduleId}/cancellations { date, reason }.
// Every APPROVED appointment of that day that has not started yet is cancelled and the students are notified.
const TYPE_LABELS = { OFFICE_HOUR: 'Office hour', SUPPORT: 'Support hour', TRAINING: 'Training hour' };
const DAY_INDEX = { SUNDAY: 0, MONDAY: 1, TUESDAY: 2, WEDNESDAY: 3, THURSDAY: 4, FRIDAY: 5, SATURDAY: 6 };
const dayLabel = (d) => d.charAt(0) + d.slice(1).toLowerCase();
const scheduleLabel = (s) =>
  `${dayLabel(s.dayOfWeek)} ${s.startTime}–${s.endTime} · ${TYPE_LABELS[s.type]} · ${s.location} · host ${s.hostId.slice(0, 8)}`;

export default function CancelOfficeHourDayPage() {
  const [form] = Form.useForm();
  const [schedules, setSchedules] = useState([]);
  const [loading, setLoading] = useState(true);
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState(null);
  const [result, setResult] = useState(null);
  const scheduleId = Form.useWatch('scheduleId', form);
  const schedule = schedules.find((s) => s.id === scheduleId);

  useEffect(() => {
    api
      .get('/office-hours')
      .then(setSchedules)
      .catch((e) => setError(e.message))
      .finally(() => setLoading(false));
  }, []);

  // Only today or later (a past date is 400) and only the weekday of the chosen schedule.
  const disabledDate = (d) =>
    d.isBefore(dayjs(), 'day') || (schedule && d.day() !== DAY_INDEX[schedule.dayOfWeek]);

  const submit = async () => {
    let values;
    try {
      values = await form.validateFields();
    } catch {
      return; // the form shows the field errors
    }
    setSaving(true);
    setError(null);
    setResult(null);
    try {
      setResult(
        await api.post(`/office-hours/${values.scheduleId}/cancellations`, {
          date: values.date.format('YYYY-MM-DD'),
          reason: values.reason.trim(),
        }),
      );
      form.resetFields(['date', 'reason']);
    } catch (e) {
      setError(e.message);
    } finally {
      setSaving(false);
    }
  };

  return (
    <>
      <Typography.Title level={3}>Cancel office hours for a day</Typography.Title>
      {error && <Alert type="error" title={error} showIcon style={{ marginBottom: 16 }} />}
      {result && (
        <Alert
          type="success"
          showIcon
          style={{ marginBottom: 16 }}
          title={`${result.date} cancelled: ${result.cancelledAppointments} appointment(s) cancelled, ${result.notifiedStudents} student(s) notified.`}
        />
      )}
      <Card style={{ maxWidth: 640 }}>
        <Form form={form} layout="vertical" requiredMark={false}>
          <Form.Item name="scheduleId" label="Office hours" rules={[{ required: true, message: 'Choose the office hours' }]}>
            <Select
              loading={loading}
              showSearch
              optionFilterProp="label"
              placeholder="Choose a weekly hour"
              options={schedules.map((s) => ({ value: s.id, label: scheduleLabel(s) }))}
              onChange={() => form.resetFields(['date'])}
            />
          </Form.Item>
          <Form.Item name="date" label="Date" rules={[{ required: true, message: 'Choose the date to cancel' }]}>
            <DatePicker disabled={!schedule} disabledDate={disabledDate} format="DD MMM YYYY" style={{ width: '100%' }} />
          </Form.Item>
          <Form.Item
            name="reason"
            label="Reason (shown to the students)"
            rules={[
              { required: true, whitespace: true, message: 'Enter a reason' },
              { min: 5, max: 500, message: 'The reason must be 5–500 characters.' },
            ]}
          >
            <Input.TextArea rows={3} maxLength={500} showCount placeholder="e.g. Instructor attending a conference" />
          </Form.Item>
          <Popconfirm
            title="Cancel this day?"
            description="All upcoming appointments of the day are cancelled and the students are notified."
            okText="Cancel the day"
            cancelText="Back"
            onConfirm={submit}
          >
            <Button type="primary" danger loading={saving}>
              Cancel the day
            </Button>
          </Popconfirm>
        </Form>
      </Card>
    </>
  );
}
