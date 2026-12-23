import { ExperimentOutlined } from '@ant-design/icons';
import { Typography } from 'antd';
import dayjs from 'dayjs';
import { useEffect, useState } from 'react';
import { api } from '../api/client';

// US-22 (#26), Mürsel: the device and the time of the lab reservation a help appointment is about.
// GET /reservations/{id} (owner, research assistant or admin) → GET /resources/{id}.
export default function RelatedReservation({ reservationId }) {
  const [text, setText] = useState(null);

  useEffect(() => {
    let ignore = false;
    const load = async () => {
      const r = await api.get(`/reservations/${reservationId}`);
      const device = await api.get(`/resources/${r.resourceId}`);
      return `${device.name} · ${dayjs(r.startsAt).format('DD.MM.YYYY HH:mm')}–${dayjs(r.endsAt).format('HH:mm')}`;
    };
    load()
      .then((t) => !ignore && setText(t))
      .catch(() => !ignore && setText('Lab reservation (details not available)')); // extra information only
    return () => {
      ignore = true;
    };
  }, [reservationId]);

  if (!text) return null;
  return (
    <Typography.Text type="secondary" style={{ display: 'block', fontSize: 12 }}>
      <ExperimentOutlined /> Lab reservation: {text}
    </Typography.Text>
  );
}
