import { Alert, App, Form, Input, Modal } from 'antd';
import { useState } from 'react';
import { api } from '../api/client';
import RelatedReservation from './RelatedReservation';
import SupportSlotFields from './SupportSlotFields';

// SCR-10 Help request – US-22 (#26), Mürsel. Opened with "Get help" on "My reservations" (SCR-02) by a STUDENT.
// GET /office-hours?type=SUPPORT → GET /office-hours/{id}/slots?onlyAvailable=true → POST /appointments with
// relatedReservationId.

const TOPIC_MIN = 10;
const TOPIC_MAX = 500;

const helpMessage = (e) => {
  if (e.code === 'FORBIDDEN') return 'You can ask for help only with your own approved or checked-in lab reservation.';
  if (e.code === 'INVALID_INTERVAL') return 'This time has already started. Please choose another time.';
  return e.message;
};

export default function HelpAppointmentModal({ reservation, onClose, onBooked }) {
  const { message } = App.useApp();
  const [form] = Form.useForm();
  const [slotsKey, setSlotsKey] = useState(0); // bumped when the chosen slot is gone, to load the free slots again
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState(null);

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
        <SupportSlotFields form={form} name="slotId" reloadKey={slotsKey} onError={setError} />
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
