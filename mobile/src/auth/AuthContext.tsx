import { useQueryClient } from '@tanstack/react-query';
import { loadOverrides, setLanguage, toLanguage } from '@/i18n';
import { setThemeMode, toThemeMode } from '@/lib/theme';
import { createContext, useCallback, useContext, useEffect, useMemo, useRef, useState, type ReactNode } from 'react';
import { api, configureApi, normalizeServerUrl, onUnauthorized, unwrap, type Schemas } from '@/api/client';
import { clearDownloadedDocuments } from '@/lib/documents';
import { registerForPush, unregisterPush } from '@/lib/push';
import { createTokenSource, signInWithBrowser, signOutOnServer } from './oidc';
import { sessionStore, type LoginPrefs, type StoredSession } from './session';

export type CurrentUser = Schemas['CurrentUserDto'];

type Status = 'loading' | 'signedOut' | 'signedIn';

interface AuthState {
  status: Status;
  me: CurrentUser | null;
  sessionExpired: boolean;
  /** KT-01: đăng nhập bằng tài khoản EMS qua trình duyệt hệ thống. Trả false khi người dùng đóng trình duyệt. */
  signIn(server: string): Promise<boolean>;
  /** Đăng nhập nhanh Dev-Token (chỉ bản phát triển; API chỉ bật ở Development). */
  login(prefs: LoginPrefs): Promise<void>;
  logout(): Promise<void>;
  can(permission: string): boolean;
}

const AuthContext = createContext<AuthState | null>(null);

/** Gắn phiên vào API: OIDC có refresh token thì tự làm mới; Dev-Token dùng token cố định. */
function attachSession(server: string, session: StoredSession): void {
  void loadOverrides(normalizeServerUrl(server)); // bản sửa chữ app của Thư viện ngôn ngữ (ADR-0013)
  configureApi(
    server,
    session.refreshToken ? createTokenSource(server, session, (s) => (s ? sessionStore.save(s) : sessionStore.clear())) : session.accessToken,
  );
}

export function AuthProvider({ children }: { children: ReactNode }) {
  const queryClient = useQueryClient();
  const [status, setStatus] = useState<Status>('loading');
  const [me, setMe] = useState<CurrentUser | null>(null);
  const [sessionExpired, setSessionExpired] = useState(false);
  const serverRef = useRef('');

  const signOutLocal = useCallback(async () => {
    await sessionStore.clear();
    clearDownloadedDocuments();
    configureApi('', null);
    queryClient.clear();
    setMe(null);
    setStatus('signedOut');
  }, [queryClient]);

  // Mở app: khôi phục phiên (còn hạn hoặc làm mới được) rồi tải /Me.
  useEffect(() => {
    let cancelled = false;
    (async () => {
      const [session, prefs] = await Promise.all([sessionStore.load(), sessionStore.loadPrefs()]);
      if (!session || !prefs?.server) {
        if (!cancelled) setStatus('signedOut');
        return;
      }
      serverRef.current = prefs.server;
      attachSession(prefs.server, session);
      try {
        const user = await unwrap(api.GET('/api/v1/Me'));
        if (cancelled) return;
        setMe(user);
        if (user.language) void setLanguage(toLanguage(user.language)); // ngôn ngữ theo tài khoản (ADR-0013)
        if (user.theme) void setThemeMode(toThemeMode(user.theme)); // Sáng/Tối/Theo máy theo tài khoản (2026-12-06)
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

  const start = useCallback(
    async (server: string, session: StoredSession, prefs: LoginPrefs) => {
      await sessionStore.save(session);
      await sessionStore.savePrefs(prefs);
      serverRef.current = server;
      attachSession(server, session);
      queryClient.clear();
      const user = await unwrap(api.GET('/api/v1/Me'));
      setMe(user);
        if (user.language) void setLanguage(toLanguage(user.language)); // ngôn ngữ theo tài khoản (ADR-0013)
        if (user.theme) void setThemeMode(toThemeMode(user.theme)); // Sáng/Tối/Theo máy theo tài khoản (2026-12-06)
      setSessionExpired(false);
      setStatus('signedIn');
      void registerForPush();
    },
    [queryClient],
  );

  const signIn = useCallback(
    async (server: string) => {
      const session = await signInWithBrowser(server);
      if (!session) return false;
      const previous = await sessionStore.loadPrefs();
      await start(server, session, { server, companyCode: previous?.companyCode ?? '', loginName: previous?.loginName ?? '' });
      return true;
    },
    [start],
  );

  const login = useCallback(
    async (prefs: LoginPrefs) => {
      configureApi(prefs.server, null);
      const token = await unwrap(api.POST('/api/v1/Auth/Dev-Token', { body: { companyCode: prefs.companyCode.trim(), loginName: prefs.loginName.trim() } }));
      await start(prefs.server, { accessToken: token.accessToken, expiresAt: token.expiresAt }, prefs);
    },
    [start],
  );

  const logout = useCallback(async () => {
    const session = await sessionStore.load();
    await unregisterPush();
    await signOutLocal();
    if (session?.idToken) await signOutOnServer(serverRef.current, session.idToken);
  }, [signOutLocal]);

  const value = useMemo<AuthState>(() => {
    // Tra quyền bằng Set (tối ưu 2026-11-29: can() gọi nhiều lần mỗi lần vẽ, trước đây quét cả mảng quyền).
    const granted = new Set(me?.permissions ?? []);
    return { status, me, sessionExpired, signIn, login, logout, can: (p) => granted.has(p) };
  }, [status, me, sessionExpired, signIn, login, logout]);
  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>;
}

export function useAuth(): AuthState {
  const ctx = useContext(AuthContext);
  if (!ctx) throw new Error('useAuth phải nằm trong AuthProvider');
  return ctx;
}
