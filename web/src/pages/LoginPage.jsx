import { Alert, Button, Form, Input, Typography } from 'antd';
import { useState } from 'react';
import { Link, Navigate, useLocation, useNavigate } from 'react-router-dom';
import { useAuth } from '../auth/AuthContext';
import AuthLayout from '../layout/AuthLayout';

export default function LoginPage() {
  const { user, login } = useAuth();
  const navigate = useNavigate();
  const location = useLocation();
  const [error, setError] = useState(null);
  const [submitting, setSubmitting] = useState(false);
  // Set by RegisterPage after a successful sign-up.
  const registeredEmail = location.state?.registeredEmail;

  if (user) return <Navigate to="/" replace />;

  const onFinish = async ({ email, password }) => {
    setSubmitting(true);
    setError(null);
    try {
      await login(email, password);
      navigate(location.state?.from?.pathname ?? '/', { replace: true });
    } catch (e) {
      setError(e.status === 401 ? 'Invalid e-mail or password.' : e.message);
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <AuthLayout title="Sign in to Bookademic">
      {registeredEmail && !error && (
        <Alert type="success" showIcon title="Your account was created. You can sign in now." style={{ marginBottom: 16 }} />
      )}
      {error && <Alert type="error" showIcon title={error} style={{ marginBottom: 16 }} />}
      <Form layout="vertical" onFinish={onFinish} initialValues={{ email: registeredEmail }}>
        <Form.Item name="email" label="School e-mail" rules={[{ required: true, type: 'email' }]}>
          <Input autoComplete="email" />
        </Form.Item>
        <Form.Item name="password" label="Password" rules={[{ required: true }]}>
          <Input.Password autoComplete="current-password" />
        </Form.Item>
        <Button type="primary" htmlType="submit" block loading={submitting}>
          Sign in
        </Button>
      </Form>
      <Typography.Paragraph style={{ marginTop: 16, marginBottom: 0, textAlign: 'center' }}>
        Don&apos;t have an account? <Link to="/register">Register</Link>
      </Typography.Paragraph>
    </AuthLayout>
  );
}
