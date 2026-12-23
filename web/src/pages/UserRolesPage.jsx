import { useEffect, useState } from 'react';
import { ReloadOutlined } from '@ant-design/icons';
import { Alert, App, Button, Card, Input, Popconfirm, Select, Space, Table, Tag, Typography } from 'antd';
import { api } from '../api/client';
import { useAuth } from '../auth/AuthContext';
import { ROLES } from '../auth/roles';

// SCR-09 Secretary & Admin Management – US-03 (#7), ADMIN only.
// GET /admin/users?search= → accounts; choose a new role → PUT /admin/users/{userId}/role { role }.
// Every change is written to the audit log on the server. The user gets the new role at the next sign-in.
const ROLE_LABELS = {
  STUDENT: 'Student',
  INSTRUCTOR: 'Instructor',
  RESEARCH_ASSISTANT: 'Research assistant',
  SECRETARY: 'Secretary',
  ADMIN: 'Admin',
};
const ROLE_COLORS = { STUDENT: 'default', INSTRUCTOR: 'blue', RESEARCH_ASSISTANT: 'cyan', SECRETARY: 'purple', ADMIN: 'red' };
const ROLE_OPTIONS = Object.values(ROLES).map((r) => ({ value: r, label: ROLE_LABELS[r] }));

const fetchUsers = (search) =>
  api.get(search ? `/admin/users?search=${encodeURIComponent(search)}` : '/admin/users');

export default function UserRolesPage() {
  const { message } = App.useApp();
  const { user: me } = useAuth();
  const [users, setUsers] = useState([]);
  const [search, setSearch] = useState('');
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState(null);
  const [pending, setPending] = useState({}); // userId -> role chosen but not saved yet
  const [saving, setSaving] = useState(null); // userId being saved

  // First load. State is set only in the promise callbacks (react-hooks/set-state-in-effect).
  useEffect(() => {
    let ignore = false;
    fetchUsers('')
      .then((data) => {
        if (!ignore) setUsers(data);
      })
      .catch((e) => {
        if (!ignore) setError(e.message);
      })
      .finally(() => {
        if (!ignore) setLoading(false);
      });
    return () => {
      ignore = true;
    };
  }, []);

  const load = async (term = search) => {
    setLoading(true);
    try {
      setUsers(await fetchUsers(term.trim()));
      setError(null);
    } catch (e) {
      setError(e.message);
    } finally {
      setLoading(false);
    }
  };

  const save = async (u) => {
    const role = pending[u.id];
    setSaving(u.id);
    try {
      const updated = await api.put(`/admin/users/${u.id}/role`, { role });
      setUsers((list) => list.map((x) => (x.id === u.id ? updated : x)));
      setPending((p) => {
        const next = { ...p };
        delete next[u.id];
        return next;
      });
      message.success(`${updated.fullName} is now ${ROLE_LABELS[updated.role]}.`);
    } catch (e) {
      message.error(e.message);
    } finally {
      setSaving(null);
    }
  };

  const columns = [
    { title: 'Name', dataIndex: 'fullName' },
    { title: 'E-mail', dataIndex: 'email' },
    {
      title: 'Current role',
      dataIndex: 'role',
      width: 170,
      render: (r) => <Tag color={ROLE_COLORS[r]}>{ROLE_LABELS[r] ?? r}</Tag>,
    },
    {
      title: 'New role',
      key: 'newRole',
      width: 380,
      render: (_, u) => {
        if (u.id === me?.id) return <Typography.Text type="secondary">You cannot change your own role.</Typography.Text>;
        const chosen = pending[u.id] ?? u.role;
        const changed = chosen !== u.role;
        return (
          <Space>
            <Select
              style={{ width: 190 }}
              value={chosen}
              options={ROLE_OPTIONS}
              aria-label={`New role for ${u.fullName}`}
              onChange={(r) => setPending((p) => ({ ...p, [u.id]: r }))}
            />
            <Popconfirm
              title="Change role?"
              description={`${u.fullName}: ${ROLE_LABELS[u.role]} → ${ROLE_LABELS[chosen]}`}
              okText="Change"
              onConfirm={() => save(u)}
              disabled={!changed}
            >
              <Button type="primary" disabled={!changed} loading={saving === u.id}>
                Save
              </Button>
            </Popconfirm>
          </Space>
        );
      },
    },
  ];

  return (
    <Card
      title="Users and roles"
      extra={
        <Button icon={<ReloadOutlined />} onClick={() => load()} loading={loading}>
          Refresh
        </Button>
      }
    >
      <Typography.Paragraph type="secondary">
        Assign staff roles. Every change is recorded in the audit log. The user gets the new role the next time they sign
        in.
      </Typography.Paragraph>
      <Input.Search
        placeholder="Search by name or e-mail"
        allowClear
        enterButton="Search"
        style={{ maxWidth: 420, marginBottom: 16 }}
        value={search}
        onChange={(e) => setSearch(e.target.value)}
        onSearch={(v) => load(v)}
      />
      {error && <Alert type="error" showIcon message={error} style={{ marginBottom: 16 }} />}
      <Table rowKey="id" columns={columns} dataSource={users} loading={loading} pagination={{ pageSize: 20 }} />
    </Card>
  );
}
