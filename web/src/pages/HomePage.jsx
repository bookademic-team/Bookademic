import { Typography } from 'antd';
import { useAuth } from '../auth/AuthContext';

export default function HomePage() {
  const { user } = useAuth();
  return <Typography.Title level={3}>Welcome, {user?.fullName ?? user?.email}</Typography.Title>;
}
