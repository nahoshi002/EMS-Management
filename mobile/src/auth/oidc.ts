import * as AuthSession from 'expo-auth-session';
import { language } from '@/i18n';
import * as WebBrowser from 'expo-web-browser';
import { normalizeServerUrl, type TokenSource } from '@/api/client';
import type { StoredSession } from './session';

/**
 * KT-01: đăng nhập OIDC với máy chủ EMS (OpenIddict trong Ems.Api) qua trình duyệt hệ thống – mã ủy quyền + PKCE (expo-auth-session).
 * Mật khẩu chỉ nhập ở trang đăng nhập của máy chủ, app không thấy mật khẩu. Client 'ems-mobile' khai báo ở Auth:Oidc:Clients của API
 * với redirect emsnah://auth/callback (app) và http://localhost:8081/auth/callback (bản web xem thử).
 */
export const OIDC_CLIENT_ID = 'ems-mobile';
const SCOPES = ['openid', 'profile', 'offline_access'];
/** Làm mới trước khi access token hết hạn bao lâu. */
export const REFRESH_MARGIN_MS = 60_000;

export class OidcLoginError extends Error {
  constructor(message: string) {
    super(message);
    this.name = 'OidcLoginError';
  }
}

/** Địa chỉ các endpoint suy từ địa chỉ máy chủ người dùng nhập (không cần tải discovery – mạng bệnh viện có thể chậm). */
export function discoveryFor(server: string): AuthSession.DiscoveryDocument {
  const base = normalizeServerUrl(server);
  return {
    authorizationEndpoint: `${base}/connect/authorize`,
    tokenEndpoint: `${base}/connect/token`,
    endSessionEndpoint: `${base}/connect/endsession`,
  };
}

export const redirectUri = () => AuthSession.makeRedirectUri({ scheme: 'emsnah', path: 'auth/callback' });
export const postLogoutRedirectUri = () => AuthSession.makeRedirectUri({ scheme: 'emsnah', path: 'auth/logout' });

export function toSession(token: AuthSession.TokenResponse, previous?: StoredSession | null): StoredSession {
  return {
    accessToken: token.accessToken,
    expiresAt: new Date((token.issuedAt + (token.expiresIn ?? 3600)) * 1000).toISOString(),
    // Refresh token xoay vòng: có token mới thì thay, không có thì giữ token cũ.
    refreshToken: token.refreshToken ?? previous?.refreshToken,
    idToken: token.idToken ?? previous?.idToken,
  };
}

/**
 * Mở trang đăng nhập của máy chủ trong trình duyệt hệ thống rồi đổi mã lấy token.
 * Trả null khi người dùng đóng trình duyệt (không phải lỗi). expo-auth-session tự kiểm state.
 */
export async function signInWithBrowser(server: string): Promise<StoredSession | null> {
  const discovery = discoveryFor(server);
  const request = new AuthSession.AuthRequest({
    clientId: OIDC_CLIENT_ID,
    scopes: SCOPES,
    redirectUri: redirectUri(),
    responseType: AuthSession.ResponseType.Code,
    usePKCE: true,
    extraParams: { ui_locales: language }, // trang đăng nhập của máy chủ cùng ngôn ngữ app (ADR-0013)
  });
  const result = await request.promptAsync(discovery);
  if (result.type === 'cancel' || result.type === 'dismiss') return null;
  if (result.type !== 'success') throw new OidcLoginError(result.type === 'error' ? (result.error?.description ?? result.error?.code ?? 'error') : result.type);

  const token = await AuthSession.exchangeCodeAsync(
    { clientId: OIDC_CLIENT_ID, code: result.params.code, redirectUri: redirectUri(), extraParams: { code_verifier: request.codeVerifier ?? '' } },
    discovery,
  );
  return toSession(token);
}

/**
 * Nguồn access token cho API: làm mới bằng refresh token khi sắp hết hạn (một lần làm mới cho nhiều yêu cầu song song).
 * Máy chủ từ chối (tài khoản khóa, phiên thu hồi, refresh token hết hạn) → persist(null), trả null → API 401 → về màn đăng nhập.
 * Lỗi mạng khi token cũ còn hạn → dùng tạm token cũ.
 */
export function createTokenSource(server: string, initial: StoredSession, persist: (s: StoredSession | null) => Promise<void>): TokenSource {
  let session: StoredSession | null = initial;
  let inflight: Promise<StoredSession | null> | null = null;

  const refresh = async (current: StoredSession): Promise<StoredSession | null> => {
    try {
      session = toSession(
        await AuthSession.refreshAsync({ clientId: OIDC_CLIENT_ID, refreshToken: current.refreshToken ?? '' }, discoveryFor(server)),
        current,
      );
    } catch (e) {
      if (!(e instanceof AuthSession.TokenError) && Date.parse(current.expiresAt) > Date.now()) return current;
      session = null;
    }
    await persist(session);
    return session;
  };

  return async () => {
    const current = session;
    if (!current) return null;
    if (!current.refreshToken || Date.parse(current.expiresAt) - Date.now() > REFRESH_MARGIN_MS) return current.accessToken;
    inflight ??= refresh(current).finally(() => {
      inflight = null;
    });
    return (await inflight)?.accessToken ?? null;
  };
}

/** Đăng xuất khỏi máy chủ (xóa cookie đăng nhập trong trình duyệt) – máy dùng chung thì người sau phải nhập lại mật khẩu. Lỗi bỏ qua. */
export async function signOutOnServer(server: string, idToken: string | undefined): Promise<void> {
  const params = new URLSearchParams({ client_id: OIDC_CLIENT_ID, post_logout_redirect_uri: postLogoutRedirectUri() });
  if (idToken) params.set('id_token_hint', idToken);
  try {
    await WebBrowser.openAuthSessionAsync(`${discoveryFor(server).endSessionEndpoint}?${params.toString()}`, postLogoutRedirectUri());
  } catch {
    /* mất mạng: phiên trên máy chủ tự hết hạn sau 8 giờ */
  }
}
