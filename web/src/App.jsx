import { Route, Routes } from 'react-router-dom';
import { ROLES, STAFF } from './auth/roles';
import AppLayout from './layout/AppLayout';
import HomePage from './pages/HomePage';
import LoginPage from './pages/LoginPage';
import NotFoundPage from './pages/NotFoundPage';
import PlaceholderPage from './pages/PlaceholderPage';
import ProtectedRoute from './routes/ProtectedRoute';

const guard = (el, roles) => <ProtectedRoute roles={roles}>{el}</ProtectedRoute>;

export default function App() {
  return (
    <Routes>
      <Route path="/login" element={<LoginPage />} />
      <Route element={guard(<AppLayout />)}>
        <Route index element={<HomePage />} />
        <Route path="office-hours/weekly" element={guard(<PlaceholderPage title="My office hours" story="US-17" />, STAFF)} />
        <Route path="office-hours/book" element={guard(<PlaceholderPage title="Book appointment" story="US-18" />, [ROLES.STUDENT])} />
        <Route path="office-hours/today" element={guard(<PlaceholderPage title="Today's appointments" story="US-19" />, STAFF)} />
      </Route>
      <Route path="*" element={<NotFoundPage />} />
    </Routes>
  );
}
