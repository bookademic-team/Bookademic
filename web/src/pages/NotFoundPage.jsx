import { Button, Result } from 'antd';
import { Link } from 'react-router-dom';

export default function NotFoundPage() {
  return <Result status="404" subTitle="The page you are looking for was not found." extra={<Link to="/"><Button>Home</Button></Link>} />;
}
