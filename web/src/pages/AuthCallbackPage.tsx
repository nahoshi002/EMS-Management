import { Alert, Button, Card, Spin } from 'antd';
import { useEffect, useRef, useState } from 'react';
import { useLocation, useNavigate } from 'react-router-dom';
import { errorMessage } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import { completeLogin, OidcError } from '@/auth/oidc';
import { vi } from '@/i18n/vi';

/** KT-01: máy chủ đăng nhập chuyển về đây kèm mã ủy quyền → đổi lấy token rồi vào trang người dùng định mở. */
export function AuthCallbackPage() {
  const { signIn } = useAuth();
  const navigate = useNavigate();
  const location = useLocation();
  const [error, setError] = useState<string | null>(null);
  const started = useRef(false); // StrictMode gọi effect hai lần – mã ủy quyền chỉ dùng được một lần.

  useEffect(() => {
    if (started.current) return;
    started.current = true;
    completeLogin(location.search)
      .then(({ token, returnPath }) => {
        signIn(token);
        navigate(returnPath, { replace: true });
      })
      .catch((e: unknown) =>
        setError(e instanceof OidcError && e.code === 'invalid_state' ? vi.auth.callbackInvalidState : `${vi.auth.callbackFailed} ${errorMessage(e)}`),
      );
  }, [location.search, navigate, signIn]);

  return (
    <div style={{ minHeight: '100vh', display: 'grid', placeItems: 'center', padding: 16, background: '#f0f2f5' }}>
      <Card style={{ width: '100%', maxWidth: 400 }}>
        {error ? (
          <>
            <Alert type="error" showIcon message={error} style={{ marginBottom: 16 }} />
            <Button type="primary" block onClick={() => navigate('/login', { replace: true })}>
              {vi.auth.backToLogin}
            </Button>
          </>
        ) : (
          <Spin tip={vi.auth.callbackWorking}>
            <div style={{ height: 80 }} />
          </Spin>
        )}
      </Card>
    </div>
  );
}
