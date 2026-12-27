import { CalendarOutlined, CheckCircleOutlined, ExperimentOutlined, MoonOutlined, SunOutlined } from '@ant-design/icons';
import { Button, Card, Col, Row, Space, Typography, theme } from 'antd';
import { useThemeMode } from '../theme/ThemeModeContext';

const FEATURES = [
  { icon: <CalendarOutlined />, text: 'Book office hours with your instructors and research assistants.' },
  { icon: <ExperimentOutlined />, text: 'Reserve lab devices after the required approval and training.' },
  { icon: <CheckCircleOutlined />, text: 'Follow every request and get notified when its status changes.' },
];

// Shared frame for the sign in and register screens (SCR-01): intro on the left, form card on the right.
export default function AuthLayout({ title, children }) {
  const { mode, toggle } = useThemeMode();
  const { token } = theme.useToken();
  const dark = mode === 'dark';

  return (
    <Row style={{ minHeight: '100vh' }}>
      <Col
        xs={24}
        md={12}
        style={{
          background: 'linear-gradient(135deg, #16191C 0%, #1E2226 55%, #0F4F4A 100%)',
          color: '#fff',
          display: 'flex',
          alignItems: 'center',
          padding: '48px 8%',
        }}
      >
        <div style={{ maxWidth: 460 }}>
          <Space size={14} align="center">
            <img src="/brand/logo-white.png" alt="Bookademic logo" width={52} height={60} style={{ objectFit: 'contain' }} />
            <div>
              <div className="app-wordmark" style={{ fontSize: 28 }}>
                Book<span>ademic</span>
              </div>
              <div className="app-tagline" style={{ color: 'rgba(255,255,255,0.7)' }}>
                ACADEMIC BOOKING SYSTEM
              </div>
            </div>
          </Space>
          <Typography.Title style={{ color: '#fff', marginTop: 32 }}>
            Office hours and lab reservations in one place
          </Typography.Title>
          <Space orientation="vertical" size="middle" style={{ marginTop: 16 }}>
            {FEATURES.map((f) => (
              <Space key={f.text} align="start" size="middle">
                <span style={{ fontSize: 20, color: '#5EEAD4' }}>{f.icon}</span>
                <Typography.Text style={{ color: 'rgba(255,255,255,0.9)', fontSize: 16 }}>{f.text}</Typography.Text>
              </Space>
            ))}
          </Space>
        </div>
      </Col>
      <Col
        xs={24}
        md={12}
        style={{
          display: 'flex',
          alignItems: 'center',
          justifyContent: 'center',
          padding: 24,
          background: token.colorBgLayout,
          position: 'relative',
        }}
      >
        <Button
          type="text"
          aria-label={dark ? 'Switch to light mode' : 'Switch to dark mode'}
          icon={dark ? <SunOutlined /> : <MoonOutlined />}
          onClick={toggle}
          style={{ position: 'absolute', top: 16, right: 16 }}
        />
        <Card title={title} style={{ width: '100%', maxWidth: 400 }}>
          {children}
        </Card>
      </Col>
    </Row>
  );
}
