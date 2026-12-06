import { useQuery, useQueryClient } from '@tanstack/react-query';
import { language, switchLanguage, toLanguage } from '@/i18n';
import { createContext, useCallback, useContext, useEffect, useMemo, useState, type ReactNode } from 'react';
import { api, onUnauthorized, unwrap, type Schemas } from '@/api/client';
import { endSessionUrl } from './oidc';
import { devTokenLogin, type DevTokenCredentials } from './providers';
import { tokenStore, type StoredToken } from './tokenStore';
import { resetPersonNames } from '@/shared/personNames';
import { applyAccountTheme } from '@/shared/ThemeMode';

export type CurrentUser = Schemas['CurrentUserDto'];

interface AuthState {
  isAuthenticated: boolean;
  /** Người dùng hiện tại từ GET /Me (null khi đang tải hoặc chưa đăng nhập). */
  me: CurrentUser | null;
  meLoading: boolean;
  /** Có thông báo phiên hết hạn cần hiện ở trang đăng nhập. */
  sessionExpired: boolean;
  /** Phiên đăng nhập qua máy chủ OIDC (có trang đổi mật khẩu, đăng xuất khỏi máy chủ). */
  isOidcSession: boolean;
  /** Đăng nhập Dev-Token (chỉ Development). */
  login(credentials: DevTokenCredentials): Promise<void>;
  /** Nhận token đã có (trang /auth/callback của OIDC). */
  signIn(token: StoredToken): void;
  /**
   * Đăng xuất. Người dùng tự đăng xuất phiên OIDC thì đăng xuất luôn khỏi máy chủ đăng nhập (xóa cookie, rời trang);
   * phiên hết hạn (401) chỉ xóa token cục bộ.
   */
  logout(options?: { endSession?: boolean }): void;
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

  // Đa ngôn ngữ (ADR-0013): tài khoản đã lưu ngôn ngữ khác ngôn ngữ đang chạy → đổi theo tài khoản (tải lại trang một lần).
  const accountLanguage = meQuery.data?.language;
  useEffect(() => {
    if (accountLanguage && toLanguage(accountLanguage) !== language) switchLanguage(toLanguage(accountLanguage));
  }, [accountLanguage]);

  // Nền tối (2026-12-06): chế độ Sáng/Tối/Theo máy của tài khoản thắng lựa chọn trên máy (không cần tải lại trang).
  const accountTheme = meQuery.data?.theme;
  useEffect(() => {
    if (accountTheme) applyAccountTheme(accountTheme);
  }, [accountTheme]);

  const logout = useCallback(
    (options?: { endSession?: boolean }) => {
      const idToken = tokenStore.get()?.idToken;
      tokenStore.clear();
      setHasToken(false);
      queryClient.clear();
      resetPersonNames();
      // Token có id token = đăng nhập qua OIDC (kể cả nút OIDC ở chế độ dev-token).
      if (options?.endSession && idToken) window.location.assign(endSessionUrl(idToken));
    },
    [queryClient],
  );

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

  const signIn = useCallback(
    (token: StoredToken) => {
      queryClient.clear();
      resetPersonNames();
      tokenStore.set(token);
      setSessionExpired(false);
      setHasToken(true);
    },
    [queryClient],
  );

  const login = useCallback(async (credentials: DevTokenCredentials) => signIn(await devTokenLogin(credentials)), [signIn]);

  const value = useMemo<AuthState>(() => {
    const permissions = new Set(meQuery.data?.permissions ?? []);
    return {
      isAuthenticated: hasToken,
      me: meQuery.data ?? null,
      meLoading: hasToken && meQuery.isPending,
      sessionExpired,
      isOidcSession: hasToken && !!tokenStore.get()?.idToken,
      login,
      signIn,
      logout,
      can: (p) => permissions.has(p),
      canAny: (ps) => ps.length === 0 || ps.some((p) => permissions.has(p)),
    };
  }, [hasToken, meQuery.data, meQuery.isPending, sessionExpired, login, signIn, logout]);

  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>;
}

export function useAuth(): AuthState {
  const ctx = useContext(AuthContext);
  if (!ctx) throw new Error('useAuth phải nằm trong <AuthProvider>.');
  return ctx;
}

