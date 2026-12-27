import { useState } from 'react';
import {
  BookOutlined, ExperimentOutlined, LogoutOutlined, MenuOutlined, MoonOutlined, ReadOutlined, SafetyOutlined,
  SnippetsOutlined, SunOutlined, UserOutlined,
} from '@ant-design/icons';
import { Avatar, Badge, Button, Divider, Drawer, Grid, Layout, Menu, Space, Tooltip, Typography, theme } from 'antd';
import { Outlet, useLocation, useNavigate } from 'react-router-dom';
import { useAuth } from '../auth/AuthContext';
import NotificationBell from '../components/NotificationBell';
import { MENU } from '../routes/menu';
import { BRAND } from '../theme/theme';
import { useThemeMode } from '../theme/ThemeModeContext';

const { Header, Sider, Content } = Layout;

const ROLE_ICON = {
  STUDENT: <ReadOutlined />,
  INSTRUCTOR: <BookOutlined />,
  RESEARCH_ASSISTANT: <ExperimentOutlined />,
  SECRETARY: <SnippetsOutlined />,
  ADMIN: <SafetyOutlined />,
};

export default function AppLayout() {
  const { user, logout, hasRole } = useAuth();
  const { mode, toggle } = useThemeMode();
  const { token } = theme.useToken();
  const navigate = useNavigate();
  const { pathname } = useLocation();
  const items = MENU.filter((m) => hasRole(m.roles)).map(({ key, label, icon }) => ({ key, label, icon }));
  const dark = mode === 'dark';
  // Below 992 px the side menu does not fit, so the same menu opens in a drawer from the header.
  const narrow = Grid.useBreakpoint().lg === false;
  const [menuOpen, setMenuOpen] = useState(false);
  const go = (path) => {
    setMenuOpen(false);
    navigate(path);
  };

  const nav = (
    <>
      <button type="button" className="app-brand" onClick={() => go('/')} aria-label="Go to the home page">
        <img src="/brand/logo-white.png" alt="" width={34} height={40} style={{ objectFit: 'contain' }} />
        <div>
          <div className="app-wordmark">
            Book<span>ademic</span>
          </div>
          <div className="app-tagline">ACADEMIC BOOKING SYSTEM</div>
        </div>
      </button>
      <Menu theme="dark" mode="inline" selectedKeys={[pathname]} items={items} onClick={(e) => go(e.key)} />
      <div className="app-signout-wrap">
        <button type="button" className="app-signout" onClick={logout}>
          <LogoutOutlined />
          <span>Sign out</span>
        </button>
      </div>
    </>
  );

  return (
    <Layout style={{ minHeight: '100vh' }}>
      {narrow ? (
        <Drawer
          rootClassName="app-menu-drawer"
          placement="left"
          size={272}
          closable={false}
          styles={{ body: { background: dark ? '#0E1012' : BRAND.graphite } }}
          open={menuOpen}
          onClose={() => setMenuOpen(false)}
        >
          {nav}
        </Drawer>
      ) : (
        <Sider className="app-sider" width={256}>
          {nav}
        </Sider>
      )}
      <Layout>
        <Header
          className="app-header"
          style={{
            display: 'flex',
            justifyContent: narrow ? 'space-between' : 'flex-end',
            alignItems: 'center',
            borderBottom: `1px solid ${token.colorBorderSecondary}`,
          }}
        >
          {narrow && (
            <Button
              type="text"
              aria-label="Open menu"
              icon={<MenuOutlined style={{ fontSize: 18 }} />}
              onClick={() => setMenuOpen(true)}
            />
          )}
          <Space size="middle" align="center">
            <Tooltip title={dark ? 'Light mode' : 'Dark mode'}>
              <Button
                type="text"
                aria-label={dark ? 'Switch to light mode' : 'Switch to dark mode'}
                icon={dark ? <SunOutlined style={{ fontSize: 18 }} /> : <MoonOutlined style={{ fontSize: 18 }} />}
                onClick={toggle}
              />
            </Tooltip>
            <NotificationBell />
            <Divider orientation="vertical" style={{ height: 24, margin: 0 }} />
            <Space size={10} align="center">
              <Badge
                offset={[-4, 30]}
                count={<span className="app-avatar-badge">{ROLE_ICON[user?.role] ?? <UserOutlined />}</span>}
              >
                <Avatar
                  size={36}
                  icon={<UserOutlined />}
                  style={{ background: dark ? '#2C3237' : '#E3E6E8', color: dark ? '#A3AAB1' : '#59616A' }}
                />
              </Badge>
              <Typography.Text strong className="app-user">
                {`${user?.fullName ?? user?.email} (${user?.role})`}
              </Typography.Text>
            </Space>
          </Space>
        </Header>
        <Content className="app-content">
          <Outlet />
        </Content>
      </Layout>
    </Layout>
  );
}
