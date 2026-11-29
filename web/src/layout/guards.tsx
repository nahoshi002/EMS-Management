import { Button, Result } from 'antd';
import type { ReactNode } from 'react';
import { Navigate, useLocation, useNavigate } from 'react-router-dom';
import { useAuth } from '@/auth/AuthContext';
import { vi } from '@/i18n/vi';

export function RequireAuth({ children }: { children: ReactNode }) {
  const { isAuthenticated } = useAuth();
  const location = useLocation();
  if (!isAuthenticated) return <Navigate to="/login" replace state={{ from: location.pathname + location.search }} />;
  return <>{children}</>;
}

/** Chặn vào trang khi thiếu quyền (chỉ để tiện dùng – API vẫn trả 403 nếu gọi thẳng). */
export function RequirePermission({ anyOf, children }: { anyOf: readonly string[]; children: ReactNode }) {
  const { canAny, me } = useAuth();
  if (me && !canAny(anyOf)) return <Forbidden />;
  return <>{children}</>;
}

export function Forbidden() {
  const navigate = useNavigate();
  return (
    <Result
      status="403"
      title="403"
      subTitle={vi.common.noPermission}
      extra={<Button onClick={() => navigate('/')}>{vi.common.backHome}</Button>}
    />
  );
}

export function NotFound() {
  const navigate = useNavigate();
  return (
    <Result
      status="404"
      title="404"
      subTitle={vi.common.notFound}
      extra={<Button onClick={() => navigate('/')}>{vi.common.backHome}</Button>}
    />
  );
}
