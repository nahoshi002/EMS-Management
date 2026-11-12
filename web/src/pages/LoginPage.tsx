import { LoginOutlined } from '@ant-design/icons';
import { Alert, Button, Card, Form, Input, Typography } from 'antd';
import { useState } from 'react';
import { Navigate, useLocation, useNavigate } from 'react-router-dom';
import { errorMessage } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import type { DevTokenCredentials } from '@/auth/providers';
import { vi } from '@/i18n/vi';

const LAST_KEY = 'ems.lastLogin';

function lastLogin(): DevTokenCredentials {
  try {
    const raw = localStorage.getItem(LAST_KEY);
    if (raw) return JSON.parse(raw) as DevTokenCredentials;
  } catch {
    /* bỏ qua */
  }
  return { companyCode: 'NAH', loginName: '' };
}

export function LoginPage() {
  const { login, isAuthenticated, sessionExpired } = useAuth();
  const navigate = useNavigate();
  const location = useLocation();
  const [error, setError] = useState<string | null>(null);
  const [loading, setLoading] = useState(false);
  const from = (location.state as { from?: string } | null)?.from ?? '/';

  if (isAuthenticated) return <Navigate to={from} replace />;

  const onFinish = async (values: DevTokenCredentials) => {
    setLoading(true);
    setError(null);
    try {
      await login(values);
      try {
        localStorage.setItem(LAST_KEY, JSON.stringify(values));
      } catch {
        /* bỏ qua */
      }
      navigate(from, { replace: true });
    } catch (e) {
      setError(`${vi.auth.failed} ${errorMessage(e)}`);
    } finally {
      setLoading(false);
    }
  };

  return (
    <div style={{ minHeight: '100vh', display: 'grid', placeItems: 'center', padding: 16, background: '#f0f2f5' }}>
      <Card style={{ width: '100%', maxWidth: 400 }}>
        <Typography.Title level={3} style={{ marginTop: 0 }}>
          {vi.app.name}
        </Typography.Title>
        <Typography.Paragraph type="secondary">{vi.auth.subtitle}</Typography.Paragraph>
        {sessionExpired && <Alert type="warning" showIcon message={vi.auth.sessionExpired} style={{ marginBottom: 16 }} />}
        {error && <Alert type="error" showIcon message={error} style={{ marginBottom: 16 }} />}
        <Form layout="vertical" initialValues={lastLogin()} onFinish={(v: DevTokenCredentials) => void onFinish(v)}>
          <Form.Item name="companyCode" label={vi.auth.companyCode} rules={[{ required: true, message: vi.common.required }]}>
            <Input autoComplete="organization" />
          </Form.Item>
          <Form.Item name="loginName" label={vi.auth.loginName} rules={[{ required: true, message: vi.common.required }]}>
            <Input autoComplete="username" autoFocus />
          </Form.Item>
          <Button type="primary" htmlType="submit" block icon={<LoginOutlined />} loading={loading}>
            {vi.auth.signIn}
          </Button>
        </Form>
        <Alert type="info" message={vi.auth.devNotice} style={{ marginTop: 16 }} />
      </Card>
    </div>
  );
}
