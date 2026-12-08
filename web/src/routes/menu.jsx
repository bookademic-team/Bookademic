import { CalendarOutlined, HomeOutlined, ScheduleOutlined, UnorderedListOutlined } from '@ant-design/icons';
import { ROLES, STAFF } from '../auth/roles';

// One entry per screen. "roles" = who sees it in the menu (undefined = everyone signed in).
export const MENU = [
  { key: '/', label: 'Home', icon: <HomeOutlined /> },
  { key: '/office-hours/weekly', label: 'My office hours', icon: <ScheduleOutlined />, roles: STAFF },
  { key: '/office-hours/book', label: 'Book appointment', icon: <CalendarOutlined />, roles: [ROLES.STUDENT] },
  { key: '/office-hours/today', label: "Today's appointments", icon: <UnorderedListOutlined />, roles: STAFF },
];
