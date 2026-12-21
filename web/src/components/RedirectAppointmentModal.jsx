import { Alert, App, Descriptions, Form, Input, Modal, Select } from 'antd';
import dayjs from 'dayjs';
import { useEffect, useState } from 'react';
import { api } from '../api/client';

// SCR-10 Redirect – US-21 (#25), Emir. Used from "Today's appointments" (SCR-05) by an INSTRUCTOR.
// GET /office-hours?type=SUPPORT → GET /office-hours/{id}/slots?onlyAvailable=true → POST /appointments/{id}/redirect.
// The old appointment becomes CANCELLED, a new one with the same topic is created and the student is notified.

const SLOT_DAYS_AHEAD = 28;
const dayLabel = (d) => d.charAt(0) + d.slice(1).toLowerCase();
const scheduleLabel = (s) => `${dayLabel(s.dayOfWeek)} ${s.startTime}–${s.endTime} · ${s.location}`;
const slotLabel = (s) => `${dayjs(s.startsAt).format('ddd DD.MM.YYYY HH:mm')}–${dayjs(s.endsAt).format('HH:mm')}`;

export default function RedirectAppointmentModal({ appointment, onClose, onRedirected }) {
  const { message } = App.useApp();
  const [form] = Form.useForm();
  const [schedules, setSchedules] = useState([]);
  const [scheduleId, setScheduleId] = useState(null);
  const [slots, setSlots] = useState([]);
  const [slotsKey, setSlotsKey] = useState(0); // bumped after a 409 to load the free slots again
  const [loadingSlots, setLoadingSlots] = useState(false);
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState(null);

  // Support hours of all research assistants. State is set only in the promise callbacks.
  useEffect(() => {
    let ignore = false;
    api
      .get('/office-hours?type=SUPPORT')
      .then((data) => !ignore && setSchedules((data ?? []).filter((s) => s.active)))
      .catch((e) => !ignore && setError(e.message));
    return () => {
      ignore = true;
    };
  }, []);

  // Free slots of the chosen support hours in the next weeks.
  useEffect(() => {
    if (!scheduleId) return undefined;
    let ignore = false;
    const from = encodeURIComponent(dayjs().toISOString());
    const to = encodeURIComponent(dayjs().add(SLOT_DAYS_AHEAD, 'day').toISOString());
    api
      .get(`/office-hours/${scheduleId}/slots?from=${from}&to=${to}&onlyAvailable=true`)
      .then((data) => !ignore && setSlots(data ?? []))
      .catch((e) => !ignore && setError(e.message))
      .finally(() => !ignore && setLoadingSlots(false));
    return () => {
      ignore = true;
    };
  }, [scheduleId, slotsKey]);

  const chooseSchedule = (id) => {
    setLoadingSlots(true);
    setSlots([]);
    form.setFieldValue('targetSlotId', undefined);
    setScheduleId(id);
  };

  const submit = async ({ targetSlotId, note }) => {
    setSaving(true);
    setError(null);
    try {
      const trimmed = note?.trim();
      await api.post(`/appointments/${appointment.id}/redirect`, trimmed ? { targetSlotId, note: trimmed } : { targetSlotId });
      message.success('The appointment was redirected. The student has been notified.');
      onRedirected();
    } catch (e) {
      setError(e.message);
      if (e.code === 'NO_AVAILABLE_SLOT') {
        // Someone booked that slot in the meantime: load the free slots again.
        form.setFieldValue('targetSlotId', undefined);
        setLoadingSlots(true);
        setSlotsKey((k) => k + 1);
      }
    } finally {
      setSaving(false);
    }
  };

  return (
    <Modal
      open
      title="Redirect to assistant"
      okText="Redirect"
      okButtonProps={{ loading: saving }}
      cancelText="Close"
      onOk={() => form.submit()}
      onCancel={onClose}
      destroyOnHidden
    >
      <Descriptions size="small" column={1} style={{ marginBottom: 16 }}>
        <Descriptions.Item label="Time">{slotLabel(appointment)}</Descriptions.Item>
        <Descriptions.Item label="Topic">{appointment.topic}</Descriptions.Item>
      </Descriptions>
      {error && <Alert type="error" showIcon title={error} style={{ marginBottom: 16 }} />}
      <Form form={form} layout="vertical" onFinish={submit}>
        <Form.Item label="Support hours" required>
          <Select
            aria-label="Support hours"
            placeholder="Choose the assistant's support hours"
            showSearch
            optionFilterProp="label"
            value={scheduleId}
            onChange={chooseSchedule}
            options={schedules.map((s) => ({ value: s.id, label: scheduleLabel(s) }))}
            notFoundContent="No support hours are defined yet."
          />
        </Form.Item>
        <Form.Item name="targetSlotId" label="Free slot" rules={[{ required: true, message: 'Choose a free slot.' }]}>
          <Select
            aria-label="Free slot"
            placeholder={scheduleId ? 'Choose a free slot' : 'Choose the support hours first'}
            disabled={!scheduleId}
            loading={loadingSlots}
            options={slots.map((s) => ({ value: s.id, label: slotLabel(s) }))}
            notFoundContent="No free slot in the next four weeks."
          />
        </Form.Item>
        <Form.Item name="note" label="Note for the assistant and the student (optional)">
          <Input.TextArea maxLength={500} showCount rows={3} />
        </Form.Item>
      </Form>
    </Modal>
  );
}
