import { Result, Spin } from 'antd';
import { Navigate, useLocation } from 'react-router-dom';
import { useAuth } from '../auth/AuthContext';

export default function ProtectedRoute({ roles, children }) {
  const { user, loading, hasRole } = useAuth();
  const location = useLocation();
  if (loading) return <Spin style={{ display: 'block', marginTop: 120 }} />;
  if (!user) return <Navigate to="/login" replace state={{ from: location }} />;
  if (!hasRole(roles)) return <Result status="403" subTitle="You do not have permission to access this page." />;
  return children;
}
