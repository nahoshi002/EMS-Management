import { useQuery } from '@tanstack/react-query';
import { Button, Card, Space, Typography } from 'antd';
import { useNavigate } from 'react-router-dom';
import { api, unwrap } from '@/api/client';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { vi } from '@/i18n/vi';

export function HomePage() {
  const { me, can } = useAuth();
  const navigate = useNavigate();
  const canDecide = can(P.workflowTask.decide);
  const tasks = useQuery({
    queryKey: ['workflowTask', 'Pending'],
    queryFn: () => unwrap(api.GET('/api/v1/Workflow_Task', { params: { query: { Status: 'Pending' } } })),
    enabled: canDecide,
  });

  return (
    <Space direction="vertical" size="large" style={{ width: '100%' }}>
      <Card>
        <Typography.Title level={3} style={{ marginTop: 0 }}>
          {vi.home.welcome(me?.loginName ?? '')}
        </Typography.Title>
        <Typography.Paragraph>{vi.home.intro}</Typography.Paragraph>
        <Typography.Text type="secondary">{vi.home.permissions(me?.permissions.length ?? 0)}</Typography.Text>
      </Card>
      {canDecide && (
        <Card>
          <Space>
            <Typography.Text strong>{vi.home.pendingTasks(tasks.data?.length ?? 0)}</Typography.Text>
            <Button type="primary" onClick={() => navigate('/approvals')}>
              {vi.home.openInbox}
            </Button>
          </Space>
        </Card>
      )}
    </Space>
  );
}
