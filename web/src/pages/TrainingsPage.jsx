import { useEffect, useState } from 'react';
import { CheckCircleOutlined, ReloadOutlined } from '@ant-design/icons';
import { Alert, App, Button, Card, DatePicker, Popconfirm, Space, Table, Tabs, Tag, Typography } from 'antd';
import dayjs from 'dayjs';
import { api } from '../api/client';

// SCR-06 Trainings – US-14 (#18), RESEARCH_ASSISTANT.
// 1. Pick a day → own TRAINING appointments of that day (GET /appointments/incoming, US-19).
// 2. "Record training completed" → POST /training-authorizations: the appointment becomes COMPLETED and the student is
//    authorized for the training's device category until the end of the semester; the approving instructor is notified.
// 3. Tabs: authorizations (GET /training-authorizations) and the instructors' lab approvals (GET /lab-approvals, US-13).

const RECORDABLE = ['APPROVED', 'COMPLETED'];
// A training can be recorded once it has started and was approved (or is already completed).
const canRecord = (r) => RECORDABLE.includes(r.status) && !dayjs(r.startsAt).isAfter(dayjs());
const time = (iso) => dayjs(iso).format('HH:mm');
const date = (d) => dayjs(d).format('DD MMM YYYY');
const student = (r) => r.studentName ?? `Student ${r.studentId.slice(0, 8)}`;

const fetchDay = (day) => api.get(`/appointments/incoming?date=${day.format('YYYY-MM-DD')}`);
const fetchAuthorizations = () => api.get('/training-authorizations');
const fetchApprovals = () => api.get('/lab-approvals?activeOnly=true');

export default function TrainingsPage() {
  const { message } = App.useApp();

  const [day, setDay] = useState(() => dayjs());
  const [appointments, setAppointments] = useState([]);
  const [dayLoading, setDayLoading] = useState(true);
  const [dayError, setDayError] = useState(null);
  const [recording, setRecording] = useState(null); // appointment id being recorded
  const [recordedIds, setRecordedIds] = useState(() => new Set());

  const [authorizations, setAuthorizations] = useState([]);
  const [approvals, setApprovals] = useState([]);
  const [listsLoading, setListsLoading] = useState(true);
  const [listsError, setListsError] = useState(null);

  // First load. State is set only in the promise callbacks (react-hooks/set-state-in-effect).
  useEffect(() => {
    let ignore = false;
    fetchDay(dayjs())
      .then((data) => {
        if (ignore) return;
        setAppointments(data);
        setDayError(null);
      })
      .catch((e) => {
        if (!ignore) setDayError(e.message);
      })
      .finally(() => {
        if (!ignore) setDayLoading(false);
      });
    Promise.all([fetchAuthorizations(), fetchApprovals()])
      .then(([a, b]) => {
        if (ignore) return;
        setAuthorizations(a);
        setApprovals(b);
        setListsError(null);
      })
      .catch((e) => {
        if (!ignore) setListsError(e.message);
      })
      .finally(() => {
        if (!ignore) setListsLoading(false);
      });
    return () => {
      ignore = true;
    };
  }, []);

  const loadDay = async (d) => {
    setDayLoading(true);
    try {
      setAppointments(await fetchDay(d));
      setDayError(null);
    } catch (e) {
      setDayError(e.message);
      setAppointments([]);
    } finally {
      setDayLoading(false);
    }
  };

  const loadLists = async () => {
    setListsLoading(true);
    try {
      const [a, b] = await Promise.all([fetchAuthorizations(), fetchApprovals()]);
      setAuthorizations(a);
      setApprovals(b);
      setListsError(null);
    } catch (e) {
      setListsError(e.message);
    } finally {
      setListsLoading(false);
    }
  };

  const changeDay = (d) => {
    const next = d ?? dayjs();
    setDay(next);
    void loadDay(next); // loadDay shows its own error
  };

  const record = async (appointment) => {
    setRecording(appointment.id);
    try {
      const authorization = await api.post('/training-authorizations', { appointmentId: appointment.id });
      message.success(
        `${student(appointment)} is authorized for ${authorization.deviceCategory} until ${date(authorization.validUntil)}.`,
      );
      setRecordedIds((ids) => new Set(ids).add(appointment.id));
      setAppointments((list) => list.map((a) => (a.id === appointment.id ? { ...a, status: 'COMPLETED' } : a)));
      await loadLists();
    } catch (e) {
      message.error(e.message);
    } finally {
      setRecording(null);
    }
  };

  const trainings = appointments.filter((a) => a.scheduleType === 'TRAINING' && a.status !== 'CANCELLED');

  const appointmentColumns = [
    { title: 'Time', dataIndex: 'startsAt', width: 120, render: (v, r) => `${time(v)}–${time(r.endsAt)}` },
    { title: 'Student', key: 'student', width: 170, render: (_, r) => student(r) },
    { title: 'Topic', dataIndex: 'topic' },
    { title: 'Status', dataIndex: 'status', width: 120, render: (s) => <Tag>{s}</Tag> },
    {
      title: '',
      key: 'action',
      width: 230,
      render: (_, r) =>
        recordedIds.has(r.id) ? (
          <Tag color="green" icon={<CheckCircleOutlined />}>
            Authorized
          </Tag>
        ) : (
          <Popconfirm
            title="Record training as completed?"
            description="The student will be authorized for this device category until the end of the semester."
            okText="Record"
            onConfirm={() => record(r)}
            disabled={!canRecord(r)}
          >
            <Button
              type="primary"
              icon={<CheckCircleOutlined />}
              loading={recording === r.id}
              disabled={!canRecord(r)}
              title={RECORDABLE.includes(r.status) && !canRecord(r) ? 'The training has not started yet' : undefined}
            >
              Record training completed
            </Button>
          </Popconfirm>
        ),
    },
  ];

  const authorizationColumns = [
    { title: 'Student', key: 'student', width: 170, render: (_, r) => student(r) },
    { title: 'Device category', dataIndex: 'deviceCategory' },
    { title: 'Valid until', dataIndex: 'validUntil', width: 140, render: date },
  ];

  const approvalColumns = [
    { title: 'Student', key: 'student', width: 170, render: (_, r) => student(r) },
    { title: 'Device category', dataIndex: 'deviceCategory' },
    { title: 'Valid until', dataIndex: 'expiresOn', width: 140, render: date },
    { title: 'Instructor', dataIndex: 'instructorId', width: 170, render: (id) => `Instructor ${id.slice(0, 8)}` },
  ];

  return (
    <>
      <Typography.Title level={3}>Trainings</Typography.Title>

      <Card title="Training appointments" style={{ marginBottom: 24 }}>
        <Space style={{ marginBottom: 16 }} wrap>
          <DatePicker value={day} onChange={changeDay} allowClear={false} format="DD MMM YYYY" />
          <Button icon={<ReloadOutlined />} onClick={() => loadDay(day)} loading={dayLoading}>
            Refresh
          </Button>
        </Space>
        {dayError && <Alert type="info" showIcon style={{ marginBottom: 16 }} title={dayError} />}
        <Table
          rowKey="id"
          size="small"
          loading={dayLoading}
          columns={appointmentColumns}
          dataSource={trainings}
          pagination={false}
          locale={{ emptyText: 'No training appointments on this day.' }}
        />
      </Card>

      <Card>
        {listsError && <Alert type="error" showIcon style={{ marginBottom: 16 }} title={listsError} />}
        <Tabs
          items={[
            {
              key: 'authorizations',
              label: `Training authorizations (${authorizations.length})`,
              children: (
                <Table
                  rowKey="id"
                  size="small"
                  loading={listsLoading}
                  columns={authorizationColumns}
                  dataSource={authorizations}
                  pagination={{ pageSize: 10 }}
                  locale={{ emptyText: 'No training authorizations yet.' }}
                />
              ),
            },
            {
              key: 'approvals',
              label: `Instructor approvals (${approvals.length})`,
              children: (
                <Table
                  rowKey="id"
                  size="small"
                  loading={listsLoading}
                  columns={approvalColumns}
                  dataSource={approvals}
                  pagination={{ pageSize: 10 }}
                  locale={{ emptyText: 'No active lab approvals.' }}
                />
              ),
            },
          ]}
        />
      </Card>
    </>
  );
}
