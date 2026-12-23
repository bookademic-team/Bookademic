import { Route, Routes } from 'react-router-dom';
import { ROLES, STAFF } from './auth/roles';
import AppLayout from './layout/AppLayout';
import BookAppointmentPage from './pages/BookAppointmentPage';
import CalendarPage from './pages/CalendarPage';
import CancelOfficeHourDayPage from './pages/CancelOfficeHourDayPage';
import HomePage from './pages/HomePage';
import LabCatalogPage from './pages/LabCatalogPage';
import LabApprovalsPage from './pages/LabApprovalsPage';
import LabRequestsPage from './pages/LabRequestsPage';
import LabReservePage from './pages/LabReservePage';
import LoginPage from './pages/LoginPage';
import MyReservationsPage from './pages/MyReservationsPage';
import NotFoundPage from './pages/NotFoundPage';
import NotificationsPage from './pages/NotificationsPage';
import OfficeHoursPage from './pages/OfficeHoursPage';

import RegisterPage from './pages/RegisterPage';
import TodayAppointmentsPage from './pages/TodayAppointmentsPage';
import ResourceManagementPage from './pages/ResourceManagementPage';
import TrainingsPage from './pages/TrainingsPage';
import UserRolesPage from './pages/UserRolesPage';
import UsageReportPage from './pages/UsageReportPage';
import ProtectedRoute from './routes/ProtectedRoute';

const guard = (el, roles) => <ProtectedRoute roles={roles}>{el}</ProtectedRoute>;
const { STUDENT, INSTRUCTOR, RESEARCH_ASSISTANT, SECRETARY, ADMIN } = ROLES;

export default function App() {
  return (
    <Routes>
      <Route path="/login" element={<LoginPage />} />
      <Route path="/register" element={<RegisterPage />} />
      <Route element={guard(<AppLayout />)}>
        <Route index element={<HomePage />} />
        <Route path="notifications" element={<NotificationsPage />} />
        <Route path="my-reservations" element={guard(<MyReservationsPage />, [STUDENT])} />
        <Route path="calendar" element={guard(<CalendarPage />, [STUDENT])} />
        <Route path="lab" element={guard(<LabCatalogPage />, [STUDENT])} />
        <Route path="lab/reserve" element={guard(<LabReservePage />, [STUDENT])} />
        <Route path="lab/requests" element={guard(<LabRequestsPage />, [RESEARCH_ASSISTANT, ADMIN])} />
        <Route path="lab-approvals" element={guard(<LabApprovalsPage />, [INSTRUCTOR])} />
        <Route path="trainings" element={guard(<TrainingsPage />, [RESEARCH_ASSISTANT])} />
        <Route path="resources/manage" element={guard(<ResourceManagementPage />, [RESEARCH_ASSISTANT, ADMIN])} />
        <Route path="office-hours/weekly" element={guard(<OfficeHoursPage />, STAFF)} />
        <Route path="office-hours/book" element={guard(<BookAppointmentPage />, [STUDENT])} />
        <Route path="office-hours/today" element={guard(<TodayAppointmentsPage />, STAFF)} />
        <Route path="office-hours/cancellations" element={guard(<CancelOfficeHourDayPage />, [SECRETARY, ADMIN])} />
        <Route path="admin/users" element={guard(<UserRolesPage />, [ADMIN])} />
        <Route path="reports/usage" element={guard(<UsageReportPage />, [SECRETARY, ADMIN])} />
      </Route>
      <Route path="*" element={<NotFoundPage />} />
    </Routes>
  );
}
