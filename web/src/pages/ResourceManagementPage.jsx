import { CheckCircleOutlined, EditOutlined, PlusOutlined, ToolOutlined } from '@ant-design/icons';
import { Alert, App, Button, Flex, Form, Input, Modal, Popconfirm, Select, Space, Table, Tag, Typography } from 'antd';
import { useEffect, useState } from 'react';
import { api } from '../api/client';

// SCR-11 Device and room catalog management – US-11 (#15), RESEARCH_ASSISTANT and ADMIN.
// Create: POST /resources · Edit: PUT /resources/{id} · List: GET /resources (US-12, Sıla).
// Maintenance – US-16 (#20): POST /resources/{id}/maintenance (reason 5–500) · DELETE /resources/{id}/maintenance.

const TYPE_OPTIONS = [
  { value: 'DEVICE', label: 'Device' },
  { value: 'ROOM', label: 'Room' },
];

const STATUS_COLOR = { AVAILABLE: 'green', MAINTENANCE: 'orange' };

const required = (label) => [{ required: true, whitespace: true, message: `${label} is required.` }];

// OpenAPI MaintenanceRequest.reason: 5–500 characters (checked after trimming, like the API).
const REASON_MIN = 5;
const REASON_MAX = 500;
const reasonRules = [
  {
    validator: (_, value) => {
      const length = (value ?? '').trim().length;
      if (length < REASON_MIN || length > REASON_MAX) {
        return Promise.reject(new Error(`The reason must be ${REASON_MIN}–${REASON_MAX} characters.`));
      }
      return Promise.resolve();
    },
  },
];

export default function ResourceManagementPage() {
  const { message } = App.useApp();
  const [form] = Form.useForm();
  const [resources, setResources] = useState([]);
  const [loading, setLoading] = useState(true);
  const [listError, setListError] = useState(null);
  const [editing, setEditing] = useState(null); // null = closed, {} = new, resource = edit
  const [saving, setSaving] = useState(false);
  const [formError, setFormError] = useState(null);
  const [maintenanceForm] = Form.useForm();
  const [maintenanceOf, setMaintenanceOf] = useState(null); // resource whose maintenance is being started
  const [maintenanceSaving, setMaintenanceSaving] = useState(false);
  const [maintenanceError, setMaintenanceError] = useState(null);

  // Load the list once. State is set only in the promise callbacks, never synchronously in the effect body.
  useEffect(() => {
    let ignore = false;
    api
      .get('/resources')
      .then((data) => {
        if (ignore) return;
        setResources(Array.isArray(data) ? data : (data?.items ?? []));
        setListError(null);
      })
      .catch((e) => {
        // Until US-12 (GET /resources) is merged the list cannot be loaded; create and edit still work.
        if (!ignore) setListError(e.message);
      })
      .finally(() => {
        if (!ignore) setLoading(false);
      });
    return () => {
      ignore = true;
    };
  }, []);

  const openForm = (resource) => {
    setFormError(null);
    form.resetFields();
    if (resource.id) form.setFieldsValue(resource);
    setEditing(resource);
  };

  const save = async (values) => {
    setSaving(true);
    setFormError(null);
    const body = { ...values, serialNumber: values.serialNumber?.trim() || null };
    try {
      const saved = editing.id
        ? await api.put(`/resources/${editing.id}`, body)
        : await api.post('/resources', body);
      setResources((list) => [saved, ...list.filter((r) => r.id !== saved.id)]);
      message.success(editing.id ? 'Resource updated.' : 'Resource added.');
      setEditing(null);
    } catch (e) {
      if (e.code === 'DUPLICATE_SERIAL_NUMBER') {
        form.setFields([{ name: 'serialNumber', errors: [e.message] }]);
      } else {
        setFormError(e.message);
      }
    } finally {
      setSaving(false);
    }
  };

  const replaceInList = (updated) => setResources((list) => list.map((r) => (r.id === updated.id ? updated : r)));

  const openMaintenance = (resource) => {
    setMaintenanceError(null);
    maintenanceForm.resetFields();
    setMaintenanceOf(resource);
  };

  const startMaintenance = async ({ reason }) => {
    setMaintenanceSaving(true);
    setMaintenanceError(null);
    try {
      const result = await api.post(`/resources/${maintenanceOf.id}/maintenance`, { reason: reason.trim() });
      replaceInList(result.resource);
      const count = result.cancelledReservations;
      message.success(
        count === 0
          ? `${result.resource.name} is now in maintenance. No reservations had to be cancelled.`
          : `${result.resource.name} is now in maintenance. ${count} future reservation${count === 1 ? ' was' : 's were'} cancelled and the owners were notified.`,
      );
      setMaintenanceOf(null);
    } catch (e) {
      setMaintenanceError(e.code === 'RESOURCE_IN_MAINTENANCE' ? 'This resource is already in maintenance. Please refresh the page.' : e.message);
    } finally {
      setMaintenanceSaving(false);
    }
  };

  const endMaintenance = async (resource) => {
    try {
      const updated = await api.delete(`/resources/${resource.id}/maintenance`);
      replaceInList(updated);
      message.success(`${updated.name} is available again.`);
    } catch (e) {
      message.error(e.message);
    }
  };

  const columns = [
    { title: 'Name', dataIndex: 'name', sorter: (a, b) => a.name.localeCompare(b.name) },
    {
      title: 'Type',
      dataIndex: 'type',
      render: (t) => TYPE_OPTIONS.find((o) => o.value === t)?.label ?? t,
      filters: TYPE_OPTIONS.map((o) => ({ text: o.label, value: o.value })),
      onFilter: (value, r) => r.type === value,
    },
    { title: 'Category', dataIndex: 'category' },
    { title: 'Location', dataIndex: 'location' },
    { title: 'Serial number', dataIndex: 'serialNumber', render: (s) => s ?? '–' },
    { title: 'Status', dataIndex: 'status', render: (s) => <Tag color={STATUS_COLOR[s]}>{s}</Tag> },
    {
      title: '',
      key: 'actions',
      render: (_, r) => (
        <Space>
          <Button icon={<EditOutlined />} onClick={() => openForm(r)}>
            Edit
          </Button>
          {r.status === 'MAINTENANCE' ? (
            <Popconfirm
              title="End maintenance?"
              description="The resource can be reserved again."
              okText="End maintenance"
              onConfirm={() => endMaintenance(r)}
            >
              <Button icon={<CheckCircleOutlined />}>End maintenance</Button>
            </Popconfirm>
          ) : (
            <Button danger icon={<ToolOutlined />} onClick={() => openMaintenance(r)}>
              Start maintenance
            </Button>
          )}
        </Space>
      ),
    },
  ];

  return (
    <>
      <Flex justify="space-between" align="center">
        <Typography.Title level={3}>Manage resources</Typography.Title>
        <Button type="primary" icon={<PlusOutlined />} onClick={() => openForm({})}>
          Add resource
        </Button>
      </Flex>

      {listError && (
        <Alert type="info" showIcon style={{ marginBottom: 16 }} message={`The resource list could not be loaded: ${listError}`} />
      )}

      <Table rowKey="id" columns={columns} dataSource={resources} loading={loading} pagination={{ pageSize: 10 }} />

      <Modal
        title={editing?.id ? 'Edit resource' : 'Add resource'}
        open={editing !== null}
        okText="Save"
        confirmLoading={saving}
        onOk={() => form.submit()}
        onCancel={() => setEditing(null)}
      >
        {formError && <Alert type="error" showIcon style={{ marginBottom: 16 }} message={formError} />}
        <Form form={form} layout="vertical" onFinish={save} initialValues={{ type: 'DEVICE' }}>
          <Form.Item name="name" label="Name" rules={[...required('Name'), { max: 120 }]}>
            <Input placeholder="Rigol DS1054Z" maxLength={120} />
          </Form.Item>
          <Form.Item name="type" label="Type" rules={[{ required: true, message: 'Type is required.' }]}>
            <Select options={TYPE_OPTIONS} />
          </Form.Item>
          <Form.Item name="category" label="Category" rules={[...required('Category'), { max: 60 }]}>
            <Input placeholder="Oscilloscope" maxLength={60} />
          </Form.Item>
          <Form.Item name="location" label="Location" rules={[...required('Location'), { max: 120 }]}>
            <Input placeholder="B-204 Electronics Lab" maxLength={120} />
          </Form.Item>
          <Form.Item name="serialNumber" label="Serial number (optional, unique)" rules={[{ max: 60 }]}>
            <Input placeholder="DS1ZA2219" maxLength={60} />
          </Form.Item>
        </Form>
      </Modal>

      <Modal
        title={`Start maintenance: ${maintenanceOf?.name ?? ''}`}
        open={maintenanceOf !== null}
        okText="Start maintenance"
        okButtonProps={{ danger: true }}
        confirmLoading={maintenanceSaving}
        onOk={() => maintenanceForm.submit()}
        onCancel={() => setMaintenanceOf(null)}
      >
        <Alert
          type="warning"
          showIcon
          style={{ marginBottom: 16 }}
          message="All future pending and approved reservations of this resource will be cancelled and their owners will be notified."
        />
        {maintenanceError && <Alert type="error" showIcon style={{ marginBottom: 16 }} message={maintenanceError} />}
        <Form form={maintenanceForm} layout="vertical" onFinish={startMaintenance}>
          <Form.Item name="reason" label="Reason" rules={reasonRules}>
            <Input.TextArea rows={3} placeholder="Calibration of the probe" maxLength={REASON_MAX} showCount />
          </Form.Item>
        </Form>
      </Modal>
    </>
  );
}
