import { language } from '@/i18n';
import { tokenStore, type StoredToken } from './tokenStore';

/**
 * KT-01: đăng nhập OIDC với máy chủ EMS (OpenIddict trong Ems.Api) – Authorization Code + PKCE, tự viết bằng Web Crypto
 * (không thêm thư viện). Máy chủ cùng nguồn với SPA: Vite proxy khi phát triển, nginx khi triển khai.
 */
export const oidcConfig = {
  clientId: import.meta.env.VITE_OIDC_CLIENT_ID ?? 'ems-web',
  scope: 'openid profile offline_access',
  authorizePath: '/connect/authorize',
  tokenPath: '/connect/token',
  endSessionPath: '/connect/endsession',
  callbackPath: '/auth/callback',
  /** Làm mới trước khi access token hết hạn bao lâu. */
  refreshMarginMs: 60_000,
};

const PENDING_KEY = 'ems.oidc.pending';

interface PendingLogin {
  state: string;
  verifier: string;
  returnPath: string;
}

interface TokenResponse {
  access_token: string;
  expires_in?: number;
  refresh_token?: string;
  id_token?: string;
}

/** Lỗi do máy chủ OIDC trả về (code = mã lỗi OAuth, vd. invalid_grant) hoặc do callback không hợp lệ. */
export class OidcError extends Error {
  readonly code?: string;

  constructor(message: string, code?: string) {
    super(message);
    this.name = 'OidcError';
    this.code = code;
  }
}

const origin = () => window.location.origin;
export const redirectUri = () => `${origin()}${oidcConfig.callbackPath}`;

export function base64Url(bytes: Uint8Array): string {
  let s = '';
  for (const b of bytes) s += String.fromCharCode(b);
  return btoa(s).replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/, '');
}

function randomString(byteLength: number): string {
  return base64Url(crypto.getRandomValues(new Uint8Array(byteLength)));
}

/** RFC 7636: code_challenge = BASE64URL(SHA256(code_verifier)). */
export async function codeChallenge(verifier: string): Promise<string> {
  const digest = await crypto.subtle.digest('SHA-256', new TextEncoder().encode(verifier));
  return base64Url(new Uint8Array(digest));
}

/** Chỉ quay về đường dẫn trong ứng dụng (chặn open redirect qua state). */
export function safeReturnPath(path: string | null | undefined): string {
  return path && path.startsWith('/') && !path.startsWith('//') && !path.startsWith('/\\') && !path.startsWith(oidcConfig.callbackPath)
    ? path
    : '/';
}

/** Tạo URL đăng nhập; state + code_verifier lưu sessionStorage để kiểm ở trang callback. */
export async function buildAuthorizeUrl(returnPath: string): Promise<string> {
  const pending: PendingLogin = { state: randomString(16), verifier: randomString(32), returnPath: safeReturnPath(returnPath) };
  sessionStorage.setItem(PENDING_KEY, JSON.stringify(pending));
  const params = new URLSearchParams({
    client_id: oidcConfig.clientId,
    response_type: 'code',
    redirect_uri: redirectUri(),
    scope: oidcConfig.scope,
    state: pending.state,
    code_challenge: await codeChallenge(pending.verifier),
    code_challenge_method: 'S256',
    ui_locales: language, // trang đăng nhập của máy chủ hiện cùng ngôn ngữ (ADR-0013)
  });
  return `${origin()}${oidcConfig.authorizePath}?${params.toString()}`;
}

export async function startLogin(returnPath: string): Promise<void> {
  window.location.assign(await buildAuthorizeUrl(returnPath));
}

function toStoredToken(r: TokenResponse, previous?: StoredToken | null): StoredToken {
  return {
    accessToken: r.access_token,
    expiresAt: new Date(Date.now() + (r.expires_in ?? 3600) * 1000).toISOString(),
    // Refresh token xoay vòng: máy chủ trả token mới thì thay, không trả thì giữ token cũ.
    refreshToken: r.refresh_token ?? previous?.refreshToken,
    idToken: r.id_token ?? previous?.idToken,
  };
}

async function postToken(body: Record<string, string>): Promise<TokenResponse> {
  const res = await fetch(`${origin()}${oidcConfig.tokenPath}`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/x-www-form-urlencoded' },
    body: new URLSearchParams({ client_id: oidcConfig.clientId, ...body }),
  });
  const json = (await res.json().catch(() => ({}))) as Partial<TokenResponse> & { error?: string; error_description?: string };
  if (!res.ok || !json.access_token) throw new OidcError(json.error_description ?? json.error ?? `HTTP ${res.status}`, json.error);
  return json as TokenResponse;
}

/** Trang /auth/callback: kiểm state, đổi mã lấy token. Trả token và đường dẫn cần quay lại. */
export async function completeLogin(search: string): Promise<{ token: StoredToken; returnPath: string }> {
  const params = new URLSearchParams(search);
  let pending: PendingLogin | null = null;
  try {
    pending = JSON.parse(sessionStorage.getItem(PENDING_KEY) ?? 'null') as PendingLogin | null;
    sessionStorage.removeItem(PENDING_KEY); // dùng một lần
  } catch {
    /* hỏng hoặc storage bị chặn → coi như không có */
  }

  const error = params.get('error');
  if (error) throw new OidcError(params.get('error_description') ?? error, error);
  const code = params.get('code');
  if (!code || !pending || params.get('state') !== pending.state) throw new OidcError('invalid_state', 'invalid_state');

  const response = await postToken({
    grant_type: 'authorization_code',
    code,
    redirect_uri: redirectUri(),
    code_verifier: pending.verifier,
  });
  return { token: toStoredToken(response), returnPath: pending.returnPath };
}

let refreshing: Promise<StoredToken | null> | null = null;

/**
 * Access token để gắn vào yêu cầu: làm mới bằng refresh token khi sắp hết hạn (một yêu cầu làm mới cho nhiều lời gọi song song).
 * Máy chủ từ chối làm mới (tài khoản khóa, phiên thu hồi, refresh token hết hạn) → xóa token, trả null → API trả 401 → về trang đăng nhập.
 */
export async function currentAccessToken(): Promise<string | null> {
  const token = tokenStore.get();
  if (!token) return null;
  if (!token.refreshToken || Date.parse(token.expiresAt) - Date.now() > oidcConfig.refreshMarginMs) return token.accessToken;

  refreshing ??= refresh(token).finally(() => {
    refreshing = null;
  });
  return (await refreshing)?.accessToken ?? null;
}

async function refresh(token: StoredToken): Promise<StoredToken | null> {
  try {
    const next = toStoredToken(await postToken({ grant_type: 'refresh_token', refresh_token: token.refreshToken ?? '' }), token);
    tokenStore.set(next);
    return next;
  } catch (e) {
    // Lỗi mạng: vẫn dùng access token cũ nếu còn hạn; máy chủ từ chối: bỏ phiên.
    if (!(e instanceof OidcError) && Date.parse(token.expiresAt) > Date.now()) return token;
    tokenStore.clear();
    return null;
  }
}

/** Đăng xuất khỏi máy chủ (xóa cookie đăng nhập) rồi quay về trang /login của SPA. */
export function endSessionUrl(idToken: string | undefined): string {
  const params = new URLSearchParams({ client_id: oidcConfig.clientId, post_logout_redirect_uri: `${origin()}/login` });
  if (idToken) params.set('id_token_hint', idToken);
  return `${origin()}${oidcConfig.endSessionPath}?${params.toString()}`;
}

/** Trang đổi mật khẩu của máy chủ đăng nhập (cần cookie đăng nhập; hết thì máy chủ hỏi đăng nhập lại). */
export const changePasswordUrl = () => `${origin()}/account/change-password?returnUrl=%2F`;
