import { useQuery, useQueryClient } from '@tanstack/react-query';
import { createContext, useCallback, useContext, useEffect, useMemo, useState, type ReactNode } from 'react';
import { api, onUnauthorized, unwrap, type Schemas } from '@/api/client';
import { authProvider, type DevTokenCredentials } from './providers';
import { tokenStore } from './tokenStore';

export type CurrentUser = Schemas['CurrentUserDto'];

interface AuthState {
  isAuthenticated: boolean;
  /** Người dùng hiện tại từ GET /Me (null khi đang tải hoặc chưa đăng nhập). */
  me: CurrentUser | null;
  meLoading: boolean;
  /** Có thông báo phiên hết hạn cần hiện ở trang đăng nhập. */
  sessionExpired: boolean;
  login(credentials: DevTokenCredentials): Promise<void>;
  logout(): void;
  can(permission: string): boolean;
  canAny(permissions: readonly string[]): boolean;
}

const AuthContext = createContext<AuthState | null>(null);

export function AuthProvider({ children }: { children: ReactNode }) {
  const queryClient = useQueryClient();
  const [hasToken, setHasToken] = useState(() => tokenStore.get() !== null);
  const [sessionExpired, setSessionExpired] = useState(false);

  const meQuery = useQuery({
    queryKey: ['me'],
    queryFn: () => unwrap(api.GET('/api/v1/Me')),
    enabled: hasToken,
    staleTime: 5 * 60_000,
    retry: false,
  });

  const logout = useCallback(() => {
    tokenStore.clear();
    setHasToken(false);
    queryClient.clear();
  }, [queryClient]);

  useEffect(
    () =>
      onUnauthorized(() => {
        if (tokenStore.get() === null || hasToken) {
          setSessionExpired(true);
          logout();
        }
      }),
    [hasToken, logout],
  );

  const login = useCallback(
    async (credentials: DevTokenCredentials) => {
      const token = await authProvider.login(credentials);
      queryClient.clear();
      tokenStore.set(token);
      setSessionExpired(false);
      setHasToken(true);
    },
    [queryClient],
  );

  const value = useMemo<AuthState>(() => {
    const permissions = new Set(meQuery.data?.permissions ?? []);
    return {
      isAuthenticated: hasToken,
      me: meQuery.data ?? null,
      meLoading: hasToken && meQuery.isPending,
      sessionExpired,
      login,
      logout,
      can: (p) => permissions.has(p),
      canAny: (ps) => ps.length === 0 || ps.some((p) => permissions.has(p)),
    };
  }, [hasToken, meQuery.data, meQuery.isPending, sessionExpired, login, logout]);

  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>;
}

export function useAuth(): AuthState {
  const ctx = useContext(AuthContext);
  if (!ctx) throw new Error('useAuth phải nằm trong <AuthProvider>.');
  return ctx;
}

/** Ẩn/hiện theo quyền chỉ để tiện dùng – máy chủ vẫn là nơi quyết định quyền. */
export function Can({ perm, children, fallback = null }: { perm: string | readonly string[]; children: ReactNode; fallback?: ReactNode }) {
  const { canAny } = useAuth();
  const list = typeof perm === 'string' ? [perm] : perm;
  return <>{canAny(list) ? children : fallback}</>;
}
