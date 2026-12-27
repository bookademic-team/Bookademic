import {
  BarChartOutlined, BellOutlined, BookOutlined, CalendarOutlined, CheckCircleOutlined, ExperimentOutlined, HomeOutlined,
  InboxOutlined, ReadOutlined, ScheduleOutlined, StopOutlined, TeamOutlined, ToolOutlined, UnorderedListOutlined,
} from '@ant-design/icons';
import { ROLES, STAFF } from '../auth/roles';

const { STUDENT, INSTRUCTOR, RESEARCH_ASSISTANT, SECRETARY, ADMIN } = ROLES;

// One entry per screen. "roles" = who sees it in the menu (undefined = everyone signed in).
export const MENU = [
  { key: '/', label: 'Home', icon: <HomeOutlined /> },
  { key: '/notifications', label: 'Notifications', icon: <BellOutlined /> },
  { key: '/my-reservations', label: 'My reservations', icon: <BookOutlined />, roles: [STUDENT] },
  { key: '/calendar', label: 'My calendar', icon: <CalendarOutlined />, roles: [STUDENT] },
  { key: '/lab', label: 'Lab catalog', icon: <ExperimentOutlined />, roles: [STUDENT] },
  { key: '/lab/reserve', label: 'Reserve lab equipment', icon: <CalendarOutlined />, roles: [STUDENT] },
  { key: '/lab/requests', label: 'Lab requests', icon: <InboxOutlined />, roles: [RESEARCH_ASSISTANT, ADMIN] },
  { key: '/lab-approvals', label: 'Lab approvals', icon: <CheckCircleOutlined />, roles: [INSTRUCTOR] },
  { key: '/trainings', label: 'Trainings', icon: <ReadOutlined />, roles: [RESEARCH_ASSISTANT] },
  { key: '/resources/manage', label: 'Manage resources', icon: <ToolOutlined />, roles: [RESEARCH_ASSISTANT, ADMIN] },
  { key: '/office-hours/weekly', label: 'My office hours', icon: <ScheduleOutlined />, roles: STAFF },
  { key: '/office-hours/book', label: 'Book appointment', icon: <CalendarOutlined />, roles: [STUDENT] },
  { key: '/office-hours/today', label: "Today's appointments", icon: <UnorderedListOutlined />, roles: STAFF },
  { key: '/office-hours/cancellations', label: 'Office hour cancellations', icon: <StopOutlined />, roles: [SECRETARY, ADMIN] },
  { key: '/reports/usage', label: 'Usage report', icon: <BarChartOutlined />, roles: [SECRETARY, ADMIN] },
  { key: '/admin/users', label: 'Users and roles', icon: <TeamOutlined />, roles: [ADMIN] },
];
