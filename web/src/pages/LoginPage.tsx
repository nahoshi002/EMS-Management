import { CheckCircleFilled, LoginOutlined, SafetyCertificateOutlined } from '@ant-design/icons';
import { Alert, Button, Divider, Form, Input, Space, Typography } from 'antd';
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
    // Giao diện 2026-12-06: hai cột – dải thương hiệu navy/đồng bên trái, biểu mẫu bên phải (hẹp thì xếp chồng). Kiểu ở global.css (.ems-login*).
    <div className="ems-login">
      <aside className="ems-login-brand">
        <div style={{ display: 'flex', alignItems: 'center', gap: 12 }}>
          <span className="ems-logo">{tx.app.shortName}</span>
          <span style={{ display: 'flex', flexDirection: 'column', lineHeight: 1.25 }}>
            <span style={{ fontWeight: 700, fontSize: 16 }}>{tx.app.brandTitle}</span>
            <span style={{ fontSize: 12, opacity: 0.75 }}>{tx.app.brandSubtitle}</span>
          </span>
        </div>
        <div className="ems-rise">
          <h2>{tx.auth.brand.headline}</h2>
          <p>{tx.auth.brand.lead}</p>
          <div className="ems-login-features">
            {[tx.auth.brand.feature1, tx.auth.brand.feature2, tx.auth.brand.feature3].map((f) => (
              <div key={f}><CheckCircleFilled aria-hidden /> {f}</div>
            ))}
          </div>
        </div>
        <span style={{ fontSize: 12, opacity: 0.6 }}>{tx.app.name}</span>
      </aside>
      <main className="ems-login-form">
        <div style={{ display: 'flex', justifyContent: 'flex-end', marginBottom: 24 }}>
          <Space size={6} wrap>
            <ThemeSwitch />
            <LanguageSwitch />
          </Space>
        </div>
        <div className="ems-login-form-inner ems-rise">
        <Typography.Text type="secondary">{tx.auth.brand.welcome}</Typography.Text>
        <Typography.Title level={2} style={{ marginTop: 4, marginBottom: 8, letterSpacing: '-0.02em' }}>
          {tx.auth.title}
        </Typography.Title>
        <Typography.Paragraph type="secondary" style={{ marginBottom: 24 }}>{authMode === 'oidc' ? tx.auth.subtitle : tx.auth.devSubtitle}</Typography.Paragraph>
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
            <Form layout="vertical" size="large" requiredMark={false} initialValues={lastLogin()} onFinish={(v: DevTokenCredentials) => void onDevToken(v)}>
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
        </div>
      </main>
    </div>
  );
}
