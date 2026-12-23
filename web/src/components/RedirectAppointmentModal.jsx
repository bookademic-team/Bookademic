import { Alert, App, Descriptions, Form, Input, Modal } from 'antd';
import { useState } from 'react';
import { api } from '../api/client';
import { slotLabel } from './slotLabel';
import SupportSlotFields from './SupportSlotFields';

// SCR-10 Redirect – US-21 (#25), Emir. Used from "Today's appointments" (SCR-05) by an INSTRUCTOR.
// GET /office-hours?type=SUPPORT → GET /office-hours/{id}/slots?onlyAvailable=true → POST /appointments/{id}/redirect.
// The old appointment becomes CANCELLED, a new one with the same topic is created and the student is notified.

export default function RedirectAppointmentModal({ appointment, onClose, onRedirected }) {
  const { message } = App.useApp();
  const [form] = Form.useForm();
  const [slotsKey, setSlotsKey] = useState(0); // bumped after a 409 to load the free slots again
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState(null);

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
        <SupportSlotFields form={form} name="targetSlotId" reloadKey={slotsKey} onError={setError} />
        <Form.Item name="note" label="Note for the assistant and the student (optional)">
          <Input.TextArea maxLength={500} showCount rows={3} />
        </Form.Item>
      </Form>
    </Modal>
  );
}
