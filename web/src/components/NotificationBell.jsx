import { BellOutlined } from '@ant-design/icons';
import { Badge, Button } from 'antd';
import { useEffect, useState } from 'react';
import { useLocation, useNavigate } from 'react-router-dom';
import { api } from '../api/client';

// CMP-01 header part – US-04 (#8): bell with the number of unread notifications, opens /notifications.
const REFRESH_MS = 60_000;

export default function NotificationBell() {
  const navigate = useNavigate();
  const { pathname } = useLocation();
  const [unread, setUnread] = useState(0);

  // Refreshes on every page change and once a minute. A failed request just keeps the last number.
  useEffect(() => {
    let ignore = false;
    const load = () =>
      api
        .get('/notifications?unreadOnly=true')
        .then((data) => {
          if (!ignore) setUnread(Array.isArray(data) ? data.length : 0);
        })
        .catch(() => {});
    void load(); // errors are already handled inside load
    const timer = setInterval(load, REFRESH_MS);
    return () => {
      ignore = true;
      clearInterval(timer);
    };
  }, [pathname]);

  return (
    <Badge count={unread} size="small" overflowCount={99}>
      <Button
        type="text"
        aria-label={`Notifications (${unread} unread)`}
        icon={<BellOutlined style={{ fontSize: 18 }} />}
        onClick={() => navigate('/notifications')}
      />
    </Badge>
  );
}
