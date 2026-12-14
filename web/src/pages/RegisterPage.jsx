import { Alert, Button, Form, Input, Typography } from 'antd';
import { useState } from 'react';
import { Link, Navigate, useNavigate } from 'react-router-dom';
import { api } from '../api/client';
import { useAuth } from '../auth/AuthContext';
import AuthLayout from '../layout/AuthLayout';

// Codes that belong to the e-mail field: shown under the field instead of the alert.
const EMAIL_ERRORS = ['EMAIL_DOMAIN_NOT_ALLOWED', 'EMAIL_ALREADY_REGISTERED'];

// US-01 (SCR-01): a student registers with a school e-mail, then signs in.
export default function RegisterPage() {
  const { user } = useAuth();
  const navigate = useNavigate();
  const [form] = Form.useForm();
  const [error, setError] = useState(null);
  const [submitting, setSubmitting] = useState(false);

  if (user) return <Navigate to="/" replace />;

  const onFinish = async ({ fullName, email, password }) => {
    setSubmitting(true);
    setError(null);
    try {
      await api.post('/auth/register', { fullName: fullName.trim(), email: email.trim(), password });
      navigate('/login', { replace: true, state: { registeredEmail: email.trim() } });
    } catch (e) {
      if (EMAIL_ERRORS.includes(e.code)) form.setFields([{ name: 'email', errors: [e.message] }]);
      else setError(e.message);
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <AuthLayout title="Create your account">
      {error && <Alert type="error" showIcon title={error} style={{ marginBottom: 16 }} />}
      <Form form={form} layout="vertical" onFinish={onFinish}>
        <Form.Item
          name="fullName"
          label="Full name"
          rules={[
            { required: true, whitespace: true },
            { min: 2, max: 100, transform: (v) => v?.trim(), message: 'Full name must be 2-100 characters.' },
          ]}
        >
          <Input autoComplete="name" />
        </Form.Item>
        <Form.Item
          name="email"
          label="School e-mail"
          extra="Use your school address (e.g. name@ankarabilim.edu.tr)."
          rules={[{ required: true, type: 'email' }, { max: 254 }]}
        >
          <Input autoComplete="email" />
        </Form.Item>
        <Form.Item
          name="password"
          label="Password"
          rules={[{ required: true }, { min: 8, max: 128, message: 'Password must be 8-128 characters.' }]}
        >
          <Input.Password autoComplete="new-password" />
        </Form.Item>
        <Form.Item
          name="confirmPassword"
          label="Confirm password"
          dependencies={['password']}
          rules={[
            { required: true },
            ({ getFieldValue }) => ({
              validator: (_, value) =>
                !value || value === getFieldValue('password')
                  ? Promise.resolve()
                  : Promise.reject(new Error('Passwords do not match.')),
            }),
          ]}
        >
          <Input.Password autoComplete="new-password" />
        </Form.Item>
        <Button type="primary" htmlType="submit" block loading={submitting}>
          Register
        </Button>
      </Form>
      <Typography.Paragraph style={{ marginTop: 16, marginBottom: 0, textAlign: 'center' }}>
        Already have an account? <Link to="/login">Sign in</Link>
      </Typography.Paragraph>
    </AuthLayout>
  );
}
