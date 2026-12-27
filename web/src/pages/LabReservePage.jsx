import { CalendarOutlined, CheckCircleFilled, CloseCircleFilled, ReloadOutlined } from '@ant-design/icons';
import { Alert, App, Button, Card, DatePicker, Flex, Form, Input, Result, Select, Space, Typography } from 'antd';
import dayjs from 'dayjs';
import { useCallback, useEffect, useMemo, useState } from 'react';
import { Link, useSearchParams } from 'react-router-dom';
import { api } from '../api/client';

// SCR-07 reservation part – US-06 (#10), Mürsel. STUDENT only.
// 1. Pick a device or room (GET /resources, US-12) and a time range, write the purpose.
// 2. "Lab approval" and "Training" badges for the category (GET /lab-approvals, GET /training-authorizations) –
//    information only, the server makes the real check (LabEligibilityPolicy).
// 3. POST /reservations → 201 PENDING; the research assistant approves it on /lab/requests (US-08).
// The catalog can open this page with ?resourceId=… to preselect a resource.

const MINUTE_STEP = 15;

// The picker allows only today and later; the server still checks "start in the past" (INVALID_INTERVAL).
const disabledDate = (d) => d && d.isBefore(dayjs().startOf('day'));

const resourceLabel = (r) => `${r.name} · ${r.category} · ${r.location}`;

function Check({ ok, okText, missingText, link, linkText }) {
  return ok ? (
    <Typography.Text type="success">
      <CheckCircleFilled /> {okText}
    </Typography.Text>
  ) : (
    <Typography.Text type="warning">
      <CloseCircleFilled /> {missingText} <Link to={link}>{linkText}</Link>
    </Typography.Text>
  );
}

export default function LabReservePage() {
  const { message } = App.useApp();
  const [form] = Form.useForm();
  const [searchParams] = useSearchParams();
  const [resources, setResources] = useState([]);
  const [approvals, setApprovals] = useState([]);
  const [trainings, setTrainings] = useState([]);
  const [loading, setLoading] = useState(true);
  const [loadError, setLoadError] = useState(null);
  const [reloadKey, setReloadKey] = useState(0);
  const [saving, setSaving] = useState(false);
  const [submitError, setSubmitError] = useState(null);
  const [created, setCreated] = useState(null); // the reservation returned by POST /reservations

  const selectedId = Form.useWatch('resourceId', form);

  // State is set only in the promise callbacks, never synchronously in the effect body.
  useEffect(() => {
    let ignore = false;
    // allSettled never rejects: if the approval or training list fails, the resource list still loads (the hints just stay empty).
    void Promise.allSettled([
      api.get('/resources'),
      api.get('/lab-approvals?activeOnly=true'),
      api.get('/training-authorizations'),
    ])
      .then(([res, appr, train]) => {
        if (ignore) return;
        setResources(res.status === 'fulfilled' ? (res.value ?? []) : []);
        setApprovals(appr.status === 'fulfilled' ? (appr.value ?? []) : []);
        setTrainings(train.status === 'fulfilled' ? (train.value ?? []) : []);
        const failed = [res, appr, train].find((r) => r.status === 'rejected');
        setLoadError(failed ? failed.reason.message : null);
      })
      .finally(() => {
        if (!ignore) setLoading(false);
      });
    return () => {
      ignore = true;
    };
  }, [reloadKey]);

  // Preselect ?resourceId=… once the list is there (only if it exists and is not in maintenance).
  useEffect(() => {
    const wanted = searchParams.get('resourceId');
    if (!wanted || form.getFieldValue('resourceId')) return;
    const match = resources.find((r) => r.id === wanted && r.status !== 'MAINTENANCE');
    if (match) form.setFieldValue('resourceId', match.id);
  }, [resources, searchParams, form]);

  const reload = useCallback(() => {
    setLoading(true);
    setReloadKey((k) => k + 1);
  }, []);

  const options = useMemo(
    () =>
      [...resources]
        .sort((a, b) => a.category.localeCompare(b.category) || a.name.localeCompare(b.name))
        .map((r) => ({
          value: r.id,
          label: r.status === 'MAINTENANCE' ? `${resourceLabel(r)} (under maintenance)` : resourceLabel(r),
          disabled: r.status === 'MAINTENANCE',
        })),
    [resources],
  );

  const selected = resources.find((r) => r.id === selectedId);
  const today = dayjs().format('YYYY-MM-DD');
  const hasApproval = selected && approvals.some((a) => a.deviceCategory === selected.category && a.active);
  const hasTraining =
    selected && trainings.some((t) => t.deviceCategory === selected.category && t.validUntil >= today);

  const submit = async ({ resourceId, interval, purpose }) => {
    setSaving(true);
    setSubmitError(null);
    try {
      const reservation = await api.post('/reservations', {
        resourceId,
        startsAt: interval[0].toISOString(),
        endsAt: interval[1].toISOString(),
        purpose: purpose?.trim() || undefined,
      });
      message.success('Request sent. It is waiting for a research assistant.');
      setCreated(reservation);
    } catch (e) {
      // 400 INVALID_INTERVAL · 403 LAB_APPROVAL_REQUIRED / TRAINING_REQUIRED · 404 · 409 RESOURCE_IN_MAINTENANCE / SLOT_UNAVAILABLE
      setSubmitError(e.message);
    } finally {
      setSaving(false);
    }
  };

  const startOver = () => {
    form.resetFields();
    setCreated(null);
    setSubmitError(null);
  };

  if (created) {
    const res = resources.find((r) => r.id === created.resourceId);
    return (
      <Result
        status="success"
        title="Reservation request sent"
        subTitle={`${res ? res.name : 'Resource'} · ${dayjs(created.startsAt).format('DD.MM.YYYY HH:mm')}–${dayjs(
          created.endsAt,
        ).format('HH:mm')} · status ${created.status}. A research assistant will approve or reject it; you will get a notification.`}
        extra={[
          <Link key="mine" to="/my-reservations">
            <Button type="primary">My reservations</Button>
          </Link>,
          <Button key="again" onClick={startOver}>
            New reservation
          </Button>,
        ]}
      />
    );
  }

  return (
    <>
      <Flex justify="space-between" align="center" wrap gap={8}>
        <Typography.Title level={3} style={{ margin: 0 }}>
          Reserve lab equipment
        </Typography.Title>
        <Button icon={<ReloadOutlined />} onClick={reload} loading={loading}>
          Refresh
        </Button>
      </Flex>

      {loadError && <Alert type="error" showIcon title={loadError} style={{ marginTop: 16 }} />}

      <Card style={{ marginTop: 16, maxWidth: 720 }}>
        <Form form={form} layout="vertical" onFinish={submit} requiredMark="optional" disabled={saving}>
          <Form.Item name="resourceId" label="Device or room" rules={[{ required: true, message: 'Pick a device or room.' }]}>
            <Select
              showSearch
              optionFilterProp="label"
              loading={loading}
              options={options}
              placeholder="Search by name, category or location"
              notFoundContent={loading ? 'Loading…' : 'No resources found.'}
            />
          </Form.Item>

          {selected && (
            <Space orientation="vertical" size={2} style={{ marginBottom: 16 }}>
              <Check
                ok={hasApproval}
                okText={`Lab approval for ${selected.category}`}
                missingText={`No active lab approval for ${selected.category}.`}
                link="/office-hours/book"
                linkText="Book an office hour with your instructor"
              />
              <Check
                ok={hasTraining}
                okText={`Training for ${selected.category}`}
                missingText={`No training for ${selected.category}.`}
                link="/office-hours/book"
                linkText="Book a training hour"
              />
            </Space>
          )}

          <Form.Item
            name="interval"
            label="Start and end"
            rules={[
              { required: true, message: 'Pick the start and the end.' },
              {
                validator: (_, v) =>
                  !v || v[1].isAfter(v[0]) ? Promise.resolve() : Promise.reject(new Error('The end must be after the start.')),
              },
            ]}
          >
            <DatePicker.RangePicker
              showTime={{ format: 'HH:mm', minuteStep: MINUTE_STEP }}
              format="DD.MM.YYYY HH:mm"
              disabledDate={disabledDate}
              style={{ width: '100%' }}
            />
          </Form.Item>

          <Form.Item name="purpose" label="Purpose">
            <Input.TextArea rows={3} maxLength={500} showCount placeholder="e.g. Measurements for my project" />
          </Form.Item>

          {submitError && <Alert type="error" showIcon title={submitError} style={{ marginBottom: 16 }} />}

          <Button type="primary" htmlType="submit" icon={<CalendarOutlined />} loading={saving}>
            Send request
          </Button>
        </Form>
      </Card>
    </>
  );
}
