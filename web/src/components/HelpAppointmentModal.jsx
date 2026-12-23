import { Alert, App, Form, Input, Modal, Select } from 'antd';
import dayjs from 'dayjs';
import { useEffect, useState } from 'react';
import { api } from '../api/client';
import RelatedReservation from './RelatedReservation';

// SCR-10 Help request – US-22 (#26), Mürsel. Opened with "Get help" on "My reservations" (SCR-02) by a STUDENT.
// GET /office-hours?type=SUPPORT → GET /office-hours/{id}/slots?onlyAvailable=true → POST /appointments with
// relatedReservationId. Same way of choosing a slot as RedirectAppointmentModal (US-21).

const SLOT_DAYS_AHEAD = 28;
const TOPIC_MIN = 10;
const TOPIC_MAX = 500;
const dayLabel = (d) => d.charAt(0) + d.slice(1).toLowerCase();
const scheduleLabel = (s) => `${dayLabel(s.dayOfWeek)} ${s.startTime}–${s.endTime} · ${s.location}`;
const slotLabel = (s) => `${dayjs(s.startsAt).format('ddd DD.MM.YYYY HH:mm')}–${dayjs(s.endsAt).format('HH:mm')}`;

const helpMessage = (e) => {
  if (e.code === 'FORBIDDEN') return 'You can ask for help only with your own approved or checked-in lab reservation.';
  if (e.code === 'INVALID_INTERVAL') return 'This time has already started. Please choose another time.';
  return e.message;
};

export default function HelpAppointmentModal({ reservation, onClose, onBooked }) {
  const { message } = App.useApp();
  const [form] = Form.useForm();
  const [schedules, setSchedules] = useState([]);
  const [scheduleId, setScheduleId] = useState(null);
  const [slots, setSlots] = useState([]);
  const [slotsKey, setSlotsKey] = useState(0); // bumped when the chosen slot is gone, to load the free slots again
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
    form.setFieldValue('slotId', undefined);
    setScheduleId(id);
  };

  const submit = async ({ slotId, topic }) => {
    setSaving(true);
    setError(null);
    try {
      await api.post('/appointments', { slotId, topic: topic.trim(), relatedReservationId: reservation.id });
      message.success('Help appointment booked. The assistant can see your reservation.');
      onBooked();
    } catch (e) {
      setError(helpMessage(e));
      if (e.code === 'SLOT_UNAVAILABLE' || e.code === 'INVALID_INTERVAL') {
        form.setFieldValue('slotId', undefined);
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
      title="Get help from an assistant"
      okText="Book help appointment"
      okButtonProps={{ loading: saving }}
      cancelText="Close"
      onOk={() => form.submit()}
      onCancel={onClose}
      destroyOnHidden
    >
      <div style={{ marginBottom: 16 }}>
        <RelatedReservation reservationId={reservation.id} />
      </div>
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
        <Form.Item name="slotId" label="Free slot" rules={[{ required: true, message: 'Choose a free slot.' }]}>
          <Select
            aria-label="Free slot"
            placeholder={scheduleId ? 'Choose a free slot' : 'Choose the support hours first'}
            disabled={!scheduleId}
            loading={loadingSlots}
            options={slots.map((s) => ({ value: s.id, label: slotLabel(s) }))}
            notFoundContent="No free slot in the next four weeks."
          />
        </Form.Item>
        <Form.Item
          name="topic"
          label="Topic"
          rules={[
            { required: true, whitespace: true, message: 'Please write what you need help with.' },
            {
              validator: (_, v) => (!v?.trim() || v.trim().length >= TOPIC_MIN
                ? Promise.resolve()
                : Promise.reject(new Error(`The topic must be at least ${TOPIC_MIN} characters.`))),
            },
          ]}
        >
          <Input.TextArea maxLength={TOPIC_MAX} showCount rows={3} placeholder="e.g. The probe shows no signal on channel 2." />
        </Form.Item>
      </Form>
    </Modal>
  );
}
