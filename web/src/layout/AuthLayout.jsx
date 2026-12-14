import { CalendarOutlined, CheckCircleOutlined, ExperimentOutlined } from '@ant-design/icons';
import { Card, Col, Row, Space, Typography } from 'antd';

const FEATURES = [
  { icon: <CalendarOutlined />, text: 'Book office hours with your instructors and research assistants.' },
  { icon: <ExperimentOutlined />, text: 'Reserve lab devices after the required approval and training.' },
  { icon: <CheckCircleOutlined />, text: 'Follow every request and get notified when its status changes.' },
];

// Shared frame for the sign in and register screens (SCR-01): intro on the left, form card on the right.
export default function AuthLayout({ title, children }) {
  return (
    <Row style={{ minHeight: '100vh' }}>
      <Col
        xs={24}
        md={12}
        style={{
          background: 'linear-gradient(135deg, #001529 0%, #0958d9 100%)',
          color: '#fff',
          display: 'flex',
          alignItems: 'center',
          padding: '48px 8%',
        }}
      >
        <div style={{ maxWidth: 460 }}>
          <Typography.Text style={{ color: 'rgba(255,255,255,0.75)', fontSize: 16, fontWeight: 600 }}>
            Bookademic
          </Typography.Text>
          <Typography.Title style={{ color: '#fff', marginTop: 8 }}>
            Office hours and lab reservations in one place
          </Typography.Title>
          <Space orientation="vertical" size="middle" style={{ marginTop: 16 }}>
            {FEATURES.map((f) => (
              <Space key={f.text} align="start" size="middle">
                <span style={{ fontSize: 20 }}>{f.icon}</span>
                <Typography.Text style={{ color: 'rgba(255,255,255,0.9)', fontSize: 16 }}>{f.text}</Typography.Text>
              </Space>
            ))}
          </Space>
        </div>
      </Col>
      <Col
        xs={24}
        md={12}
        style={{ display: 'flex', alignItems: 'center', justifyContent: 'center', padding: 24, background: '#f5f5f5' }}
      >
        <Card title={title} style={{ width: '100%', maxWidth: 400 }}>
          {children}
        </Card>
      </Col>
    </Row>
  );
}
