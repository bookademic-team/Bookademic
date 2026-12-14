import { Empty, Typography } from 'antd';

// Temporary screen until the story that owns it is implemented.
export default function PlaceholderPage({ title, story }) {
  return (
    <>
      <Typography.Title level={3}>{title}</Typography.Title>
      <Empty description={`Coming with ${story}`} />
    </>
  );
}
