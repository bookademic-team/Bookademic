import { useEffect, useState } from 'react';
import { CheckCircleOutlined, ReloadOutlined } from '@ant-design/icons';
import { Alert, App, AutoComplete, Button, Card, DatePicker, Form, Modal, Space, Switch, Table, Tag, Typography } from 'antd';
import dayjs from 'dayjs';
import { api } from '../api/client';

// SCR-05 lab-approval part – US-13 (#17), INSTRUCTOR.
// 1. Pick a day → own OFFICE_HOUR appointments of that day (GET /appointments/incoming, US-19).
// 2. "Grant lab approval" on an APPROVED or COMPLETED meeting → POST /lab-approvals.
// 3. Approvals I granted → GET /lab-approvals (the research assistant sees the same rows in the lab panel).

const GRANTABLE = ['APPROVED', 'COMPLETED'];
const time = (iso) => dayjs(iso).format('HH:mm');
const student = (r) => r.studentName ?? `Student ${r.studentId.slice(0, 8)}`;

const fetchDay = (date) => api.get(`/appointments/incoming?date=${date.format('YYYY-MM-DD')}`);
const fetchApprovals = (activeOnly) => api.get(`/lab-approvals?activeOnly=${activeOnly}`);
// Categories as written on the resources (US-11), so US-06 matches them exactly. Empty until US-12 lists resources.
const fetchCategories = () =>
  api
    .get('/resources')
    .then((data) => [...new Set((Array.isArray(data) ? data : (data?.items ?? [])).map((r) => r.category))].sort((a, b) => a.localeCompare(b)))
    .catch(() => []);

export default function LabApprovalsPage() {
  const { message } = App.useApp();
  const [form] = Form.useForm();

  const [date, setDate] = useState(() => dayjs());
  const [appointments, setAppointments] = useState([]);
  const [dayLoading, setDayLoading] = useState(true);
  const [dayError, setDayError] = useState(null);

  const [activeOnly, setActiveOnly] = useState(true);
  const [approvals, setApprovals] = useState([]);
  const [approvalsLoading, setApprovalsLoading] = useState(true);
  const [approvalsError, setApprovalsError] = useState(null);

  const [categories, setCategories] = useState([]);
  const [granting, setGranting] = useState(null); // the appointment the modal is open for
  const [saving, setSaving] = useState(false);
  const [formError, setFormError] = useState(null);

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
    fetchApprovals(true)
      .then((data) => {
        if (ignore) return;
        setApprovals(data);
        setApprovalsError(null);
      })
      .catch((e) => {
        if (!ignore) setApprovalsError(e.message);
      })
      .finally(() => {
        if (!ignore) setApprovalsLoading(false);
      });
    // fetchCategories never rejects (it falls back to []), so the promise is not awaited here.
    void fetchCategories().then((data) => {
      if (!ignore) setCategories(data);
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

  const loadApprovals = async (onlyActive) => {
    setApprovalsLoading(true);
    try {
      setApprovals(await fetchApprovals(onlyActive));
      setApprovalsError(null);
    } catch (e) {
      setApprovalsError(e.message);
    } finally {
      setApprovalsLoading(false);
    }
  };

  const changeDate = (d) => {
    const next = d ?? dayjs();
    setDate(next);
    void loadDay(next); // loadDay shows its own error
  };

  const changeActiveOnly = (value) => {
    setActiveOnly(value);
    void loadApprovals(value); // loadApprovals shows its own error
  };

  const openGrant = (appointment) => {
    setFormError(null);
    form.resetFields();
    form.setFieldsValue({ expiresOn: dayjs().add(3, 'month') });
    setGranting(appointment);
  };

  const grant = async (values) => {
    setSaving(true);
    setFormError(null);
    try {
      const approval = await api.post('/lab-approvals', {
        appointmentId: granting.id,
        deviceCategory: values.deviceCategory.trim(),
        expiresOn: values.expiresOn.format('YYYY-MM-DD'),
      });
      message.success(`Lab access approved until ${dayjs(approval.expiresOn).format('DD MMM YYYY')}.`);
      setGranting(null);
      await loadApprovals(activeOnly);
    } catch (e) {
      setFormError(e.message);
    } finally {
      setSaving(false);
    }
  };

  const officeHours = appointments.filter((a) => a.scheduleType === 'OFFICE_HOUR' && a.status !== 'CANCELLED');

  const appointmentColumns = [
    { title: 'Time', dataIndex: 'startsAt', width: 120, render: (v, r) => `${time(v)}–${time(r.endsAt)}` },
    { title: 'Student', key: 'student', width: 170, render: (_, r) => student(r) },
    { title: 'Topic', dataIndex: 'topic' },
    { title: 'Status', dataIndex: 'status', width: 120, render: (s) => <Tag>{s}</Tag> },
    {
      title: '',
      key: 'action',
      width: 190,
      render: (_, r) => (
        <Button
          type="primary"
          icon={<CheckCircleOutlined />}
          disabled={!GRANTABLE.includes(r.status)}
          onClick={() => openGrant(r)}
        >
          Grant lab approval
        </Button>
      ),
    },
  ];

  const approvalColumns = [
    { title: 'Student', key: 'student', width: 170, render: (_, r) => student(r) },
    { title: 'Device category', dataIndex: 'deviceCategory' },
    { title: 'Valid until', dataIndex: 'expiresOn', width: 140, render: (d) => dayjs(d).format('DD MMM YYYY') },
    {
      title: 'Status',
      dataIndex: 'active',
      width: 110,
      render: (active) => <Tag color={active ? 'green' : 'default'}>{active ? 'Active' : 'Expired'}</Tag>,
    },
    { title: 'Granted', dataIndex: 'createdAt', width: 150, render: (d) => dayjs(d).format('DD MMM YYYY HH:mm') },
  ];

  return (
    <>
      <Typography.Title level={3}>Lab approvals</Typography.Title>

      <Card title="Office-hour meetings" style={{ marginBottom: 24 }}>
        <Space style={{ marginBottom: 16 }} wrap>
          <DatePicker value={date} onChange={changeDate} allowClear={false} format="DD MMM YYYY" />
          <Button icon={<ReloadOutlined />} onClick={() => loadDay(date)} loading={dayLoading}>
            Refresh
          </Button>
        </Space>
        {dayError && <Alert type="info" showIcon style={{ marginBottom: 16 }} title={dayError} />}
        <Table
          rowKey="id"
          size="small"
          loading={dayLoading}
          columns={appointmentColumns}
          dataSource={officeHours}
          pagination={false}
          locale={{ emptyText: 'No office-hour meetings on this day.' }}
        />
      </Card>

      <Card
        title="Approvals I granted"
        extra={
          <Space>
            Active only
            <Switch checked={activeOnly} onChange={changeActiveOnly} />
          </Space>
        }
      >
        {approvalsError && <Alert type="error" showIcon style={{ marginBottom: 16 }} title={approvalsError} />}
        <Table
          rowKey="id"
          size="small"
          loading={approvalsLoading}
          columns={approvalColumns}
          dataSource={approvals}
          pagination={{ pageSize: 10 }}
          locale={{ emptyText: 'No lab approvals yet.' }}
        />
      </Card>

      <Modal
        title={granting ? `Grant lab approval – ${student(granting)}` : 'Grant lab approval'}
        open={granting !== null}
        okText="Grant"
        confirmLoading={saving}
        onOk={() => form.submit()}
        onCancel={() => setGranting(null)}
      >
        {formError && <Alert type="error" showIcon style={{ marginBottom: 16 }} title={formError} />}
        <Form form={form} layout="vertical" onFinish={grant}>
          <Form.Item
            name="deviceCategory"
            label="Device category"
            rules={[{ required: true, whitespace: true, message: 'Device category is required.' }, { max: 60 }]}
          >
            <AutoComplete
              options={categories.map((c) => ({ value: c }))}
              placeholder="Oscilloscope"
              filterOption={(input, option) => option.value.toLowerCase().includes(input.toLowerCase())}
            />
          </Form.Item>
          <Form.Item
            name="expiresOn"
            label="Valid until"
            rules={[{ required: true, message: 'End date is required.' }]}
          >
            <DatePicker
              format="DD MMM YYYY"
              style={{ width: '100%' }}
              disabledDate={(d) => d.isBefore(dayjs(), 'day')}
            />
          </Form.Item>
        </Form>
      </Modal>
    </>
  );
}
