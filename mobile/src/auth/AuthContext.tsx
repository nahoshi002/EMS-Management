import { useQueryClient } from '@tanstack/react-query';
import { createContext, useCallback, useContext, useEffect, useMemo, useState, type ReactNode } from 'react';
import { api, configureApi, onUnauthorized, unwrap, type Schemas } from '@/api/client';
import { clearDownloadedDocuments } from '@/lib/documents';
import { registerForPush, unregisterPush } from '@/lib/push';
import { sessionStore, type LoginPrefs } from './session';

export type CurrentUser = Schemas['CurrentUserDto'];

type Status = 'loading' | 'signedOut' | 'signedIn';

interface AuthState {
  status: Status;
  me: CurrentUser | null;
  sessionExpired: boolean;
  /** Đăng nhập Dev-Token (KT-01 chưa chốt – cùng lớp xác thực thay thế được như web). */
  login(prefs: LoginPrefs): Promise<void>;
  logout(): Promise<void>;
  can(permission: string): boolean;
}

const AuthContext = createContext<AuthState | null>(null);

export function AuthProvider({ children }: { children: ReactNode }) {
  const queryClient = useQueryClient();
  const [status, setStatus] = useState<Status>('loading');
  const [me, setMe] = useState<CurrentUser | null>(null);
  const [sessionExpired, setSessionExpired] = useState(false);

  const signOutLocal = useCallback(async () => {
    await sessionStore.clear();
    clearDownloadedDocuments();
    configureApi('', null);
    queryClient.clear();
    setMe(null);
    setStatus('signedOut');
  }, [queryClient]);

  // Mở app: khôi phục phiên còn hạn rồi tải /Me.
  useEffect(() => {
    let cancelled = false;
    (async () => {
      const [session, prefs] = await Promise.all([sessionStore.load(), sessionStore.loadPrefs()]);
      if (!session || !prefs?.server) {
        if (!cancelled) setStatus('signedOut');
        return;
      }
      configureApi(prefs.server, session.accessToken);
      try {
        const user = await unwrap(api.GET('/api/v1/Me'));
        if (cancelled) return;
        setMe(user);
        setStatus('signedIn');
        void registerForPush();
      } catch {
        if (!cancelled) await signOutLocal();
      }
    })();
    return () => {
      cancelled = true;
    };
  }, [signOutLocal]);

  useEffect(
    () =>
      onUnauthorized(() => {
        setSessionExpired(true);
        void signOutLocal();
      }),
    [signOutLocal],
  );

  const login = useCallback(
    async (prefs: LoginPrefs) => {
      configureApi(prefs.server, null);
      const token = await unwrap(api.POST('/api/v1/Auth/Dev-Token', { body: { companyCode: prefs.companyCode.trim(), loginName: prefs.loginName.trim() } }));
      await sessionStore.save({ accessToken: token.accessToken, expiresAt: token.expiresAt });
      await sessionStore.savePrefs(prefs);
      configureApi(prefs.server, token.accessToken);
      queryClient.clear();
      const user = await unwrap(api.GET('/api/v1/Me'));
      setMe(user);
      setSessionExpired(false);
      setStatus('signedIn');
      void registerForPush();
    },
    [queryClient],
  );

  const logout = useCallback(async () => {
    await unregisterPush();
    await signOutLocal();
  }, [signOutLocal]);

  const value = useMemo<AuthState>(
    () => ({ status, me, sessionExpired, login, logout, can: (p) => me?.permissions.includes(p) ?? false }),
    [status, me, sessionExpired, login, logout],
  );
  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>;
}

export function useAuth(): AuthState {
  const ctx = useContext(AuthContext);
  if (!ctx) throw new Error('useAuth phải nằm trong AuthProvider');
  return ctx;
}
