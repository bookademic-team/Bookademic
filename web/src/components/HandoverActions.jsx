import { ExportOutlined, ImportOutlined } from '@ant-design/icons';
import { Alert, App, Button, Input, Modal, Popconfirm, Typography } from 'antd';
import dayjs from 'dayjs';
import { useState } from 'react';
import { api } from '../api/client';

// SCR-08 check-out / return part – US-15 (#19), Mirac. RESEARCH_ASSISTANT only.
// APPROVED → "Hand over": POST /reservations/{id}/handover-code shows a one-time 6-digit code, POST …/check-in verifies it.
// CHECKED_IN → "Record return": POST …/return.
export default function HandoverActions({ reservation, title, onChanged }) {
  const { message } = App.useApp();
  const [open, setOpen] = useState(false);
  const [issued, setIssued] = useState(null); // { code, expiresAt }
  const [entered, setEntered] = useState('');
  const [error, setError] = useState(null);
  const [busy, setBusy] = useState(false);

  const openDialog = () => {
    setIssued(null);
    setEntered('');
    setError(null);
    setOpen(true);
  };

  const run = async (action) => {
    setBusy(true);
    setError(null);
    try {
      await action();
    } catch (e) {
      setError(e.code === 'RESOURCE_IN_MAINTENANCE' ? 'This device is under maintenance and cannot be handed over.' : e.message);
    } finally {
      setBusy(false);
    }
  };

  const generate = () =>
    run(async () => {
      setIssued(await api.post(`/reservations/${reservation.id}/handover-code`));
      setEntered('');
    });

  const checkOut = () =>
    run(async () => {
      await api.post(`/reservations/${reservation.id}/check-in`, { code: entered });
      message.success('Device handed over.');
      setOpen(false);
      onChanged();
    });

  const recordReturn = async () => {
    try {
      await api.post(`/reservations/${reservation.id}/return`);
      message.success('Return recorded.');
    } catch (e) {
      message.error(e.message);
    } finally {
      onChanged();
    }
  };

  if (reservation.status === 'CHECKED_IN')
    return (
      <Popconfirm title="Has the device been returned?" okText="Record" onConfirm={recordReturn}>
        <Button size="small" type="primary" icon={<ImportOutlined />}>
          Record return
        </Button>
      </Popconfirm>
    );

  if (reservation.status !== 'APPROVED') return null;

  return (
    <>
      <Button size="small" type="primary" icon={<ExportOutlined />} onClick={openDialog}>
        Hand over
      </Button>
      <Modal
        open={open}
        title="Hand over the device"
        okText="Check out"
        okButtonProps={{ disabled: !/^\d{6}$/.test(entered), loading: busy }}
        cancelText="Close"
        onOk={checkOut}
        onCancel={() => setOpen(false)}
        destroyOnHidden
      >
        <Typography.Paragraph>
          {title}. Generate a one-time code, then enter it to check the device out.
        </Typography.Paragraph>
        <Button onClick={generate} loading={busy}>
          {issued ? 'Generate a new code' : 'Generate code'}
        </Button>
        {issued && (
          <Typography.Paragraph style={{ marginTop: 16 }}>
            <Typography.Text strong style={{ fontSize: 28, letterSpacing: 6 }} data-testid="handover-code">
              {issued.code}
            </Typography.Text>
            <br />
            <Typography.Text type="secondary">Valid until {dayjs(issued.expiresAt).format('HH:mm')}</Typography.Text>
          </Typography.Paragraph>
        )}
        <Input
          aria-label="Handover code"
          style={{ marginTop: 16 }}
          value={entered}
          onChange={(e) => setEntered(e.target.value.trim())}
          maxLength={6}
          inputMode="numeric"
          autoComplete="off"
          placeholder="6-digit code"
        />
        {error && <Alert type="error" showIcon title={error} style={{ marginTop: 16 }} />}
      </Modal>
    </>
  );
}
