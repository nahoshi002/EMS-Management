import { LoginOutlined, SafetyCertificateOutlined } from '@ant-design/icons';
import { Alert, Button, Card, Divider, Form, Input, Space, Typography } from 'antd';
import { useState } from 'react';
import { Navigate, useLocation, useNavigate } from 'react-router-dom';
import { errorMessage } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import { startLogin } from '@/auth/oidc';
import { authMode, type DevTokenCredentials } from '@/auth/providers';
import { tx } from '@/i18n';
import { LanguageSwitch } from '@/shared/LanguageSwitch';
import { ThemeSwitch } from '@/shared/ThemeMode';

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

/**
 * KT-01: chế độ 'oidc' chỉ có nút chuyển sang trang đăng nhập của máy chủ EMS (mật khẩu không đi qua SPA).
 * Chế độ 'dev-token' (Development) giữ form đăng nhập nhanh và thêm nút OIDC để thử luồng thật.
 */
export function LoginPage() {
  const { login, isAuthenticated, sessionExpired } = useAuth();
  const navigate = useNavigate();
  const location = useLocation();
  const [error, setError] = useState<string | null>(null);
  const [loading, setLoading] = useState(false);
  const [redirecting, setRedirecting] = useState(false);
  const from = (location.state as { from?: string } | null)?.from ?? '/';

  if (isAuthenticated) return <Navigate to={from} replace />;

  const onDevToken = async (values: DevTokenCredentials) => {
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
      setError(`${tx.auth.failed} ${errorMessage(e)}`);
    } finally {
      setLoading(false);
    }
  };

  const onOidc = () => {
    setRedirecting(true);
    startLogin(from).catch((e: unknown) => {
      setRedirecting(false);
      setError(`${tx.auth.failed} ${errorMessage(e)}`);
    });
  };

  const oidcButton = (primary: boolean) => (
    <Button type={primary ? 'primary' : 'default'} block icon={<SafetyCertificateOutlined />} loading={redirecting} onClick={onOidc}>
      {tx.auth.oidcSignIn}
    </Button>
  );

  return (
    <div style={{ minHeight: '100vh', display: 'grid', placeItems: 'center', padding: 16, background: 'var(--ems-bg-layout)' }}>
      <Card style={{ width: '100%', maxWidth: 400 }}>
        <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'flex-start', gap: 8 }}>
          <Typography.Title level={3} style={{ marginTop: 0 }}>
            {tx.app.name}
          </Typography.Title>
          <Space size={6} wrap style={{ justifyContent: "flex-end" }}>
            <ThemeSwitch />
            <LanguageSwitch />
          </Space>
        </div>
        <Typography.Paragraph type="secondary">{authMode === 'oidc' ? tx.auth.subtitle : tx.auth.devSubtitle}</Typography.Paragraph>
        {sessionExpired && <Alert type="warning" showIcon message={tx.auth.sessionExpired} style={{ marginBottom: 16 }} />}
        {error && <Alert type="error" showIcon message={error} style={{ marginBottom: 16 }} />}
        {authMode === 'oidc' ? (
          <>
            {oidcButton(true)}
            <Typography.Paragraph type="secondary" style={{ marginTop: 16, marginBottom: 0 }}>
              {tx.auth.oidcHint}
            </Typography.Paragraph>
          </>
        ) : (
          <>
            <Form layout="vertical" initialValues={lastLogin()} onFinish={(v: DevTokenCredentials) => void onDevToken(v)}>
              <Form.Item name="companyCode" label={tx.auth.companyCode} rules={[{ required: true, message: tx.common.required }]}>
                <Input autoComplete="organization" />
              </Form.Item>
              <Form.Item name="loginName" label={tx.auth.loginName} rules={[{ required: true, message: tx.common.required }]}>
                <Input autoComplete="username" autoFocus />
              </Form.Item>
              <Button type="primary" htmlType="submit" block icon={<LoginOutlined />} loading={loading}>
                {tx.auth.signIn}
              </Button>
            </Form>
            <Alert type="info" message={tx.auth.devNotice} style={{ marginTop: 16 }} />
            <Divider plain>{tx.auth.orOidc}</Divider>
            {oidcButton(false)}
          </>
        )}
      </Card>
    </div>
  );
}
