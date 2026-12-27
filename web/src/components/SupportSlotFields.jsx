import { Form, Select } from 'antd';
import dayjs from 'dayjs';
import { useEffect, useState } from 'react';
import { api } from '../api/client';
import { slotLabel } from './slotLabel';

// The two form fields "Support hours" and "Free slot", shared by the redirect dialog (US-21, Emir) and the help
// dialog (US-22, Mürsel): GET /office-hours?type=SUPPORT → GET /office-hours/{id}/slots?onlyAvailable=true.
// `name` = form field of the chosen slot id; change `reloadKey` to load the free slots again; `onError` must be stable.

const SLOT_DAYS_AHEAD = 28;
const dayLabel = (d) => d.charAt(0) + d.slice(1).toLowerCase();
const scheduleLabel = (s) => `${dayLabel(s.dayOfWeek)} ${s.startTime}–${s.endTime} · ${s.location}`;

export default function SupportSlotFields({ form, name, reloadKey, onError }) {
  const [schedules, setSchedules] = useState([]);
  const [scheduleId, setScheduleId] = useState(null);
  const [slots, setSlots] = useState([]);
  const [loadedFor, setLoadedFor] = useState(null); // the request whose answer is in `slots`
  const requestKey = scheduleId && `${scheduleId}/${reloadKey}`;
  const loading = loadedFor !== requestKey;

  // Support hours of all research assistants. State is set only in the promise callbacks.
  useEffect(() => {
    let ignore = false;
    api
      .get('/office-hours?type=SUPPORT')
      .then((data) => !ignore && setSchedules((data ?? []).filter((s) => s.active)))
      .catch((e) => !ignore && onError(e.message));
    return () => {
      ignore = true;
    };
  }, [onError]);

  // Free slots of the chosen support hours in the next weeks.
  useEffect(() => {
    if (!scheduleId) return undefined;
    let ignore = false;
    const from = encodeURIComponent(dayjs().toISOString());
    const to = encodeURIComponent(dayjs().add(SLOT_DAYS_AHEAD, 'day').toISOString());
    api
      .get(`/office-hours/${scheduleId}/slots?from=${from}&to=${to}&onlyAvailable=true`)
      .then((data) => !ignore && setSlots(data ?? []))
      .catch((e) => {
        if (ignore) return;
        setSlots([]);
        onError(e.message);
      })
      .finally(() => !ignore && setLoadedFor(requestKey));
    return () => {
      ignore = true;
    };
  }, [scheduleId, requestKey, onError]);

  const chooseSchedule = (id) => {
    form.setFieldValue(name, undefined);
    setScheduleId(id);
  };

  return (
    <>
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
      <Form.Item name={name} label="Free slot" rules={[{ required: true, message: 'Choose a free slot.' }]}>
        <Select
          aria-label="Free slot"
          placeholder={scheduleId ? 'Choose a free slot' : 'Choose the support hours first'}
          disabled={!scheduleId}
          loading={loading}
          options={loading ? [] : slots.map((s) => ({ value: s.id, label: slotLabel(s) }))}
          notFoundContent={loading ? 'Loading…' : 'No free slot in the next four weeks.'}
        />
      </Form.Item>
    </>
  );
}
