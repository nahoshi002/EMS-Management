import { afterEach, describe, expect, it, vi } from 'vitest';
import { buildAuthorizeUrl, codeChallenge, completeLogin, currentAccessToken, endSessionUrl, OidcError, safeReturnPath } from './oidc';
import { tokenStore } from './tokenStore';

const inMs = (ms: number) => new Date(Date.now() + ms).toISOString();

function mockTokenEndpoint(status: number, body: object) {
  const fetchMock = vi.fn().mockResolvedValue(new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } }));
  vi.stubGlobal('fetch', fetchMock);
  return fetchMock;
}

const formOf = (call: unknown[]) => new URLSearchParams(String((call[1] as RequestInit).body));

afterEach(() => {
  vi.unstubAllGlobals();
  tokenStore.clear();
});

describe('oidc – PKCE', () => {
  it('code_challenge đúng ví dụ của RFC 7636 (phụ lục B)', async () => {
    expect(await codeChallenge('dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk')).toBe('E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM');
  });

  it('URL đăng nhập có client, redirect về /auth/callback, S256 và state ngẫu nhiên', async () => {
    const a = new URL(await buildAuthorizeUrl('/hr/employees?page=2'));
    const b = new URL(await buildAuthorizeUrl('/'));
    expect(a.pathname).toBe('/connect/authorize');
    expect(a.searchParams.get('client_id')).toBe('ems-web');
    expect(a.searchParams.get('response_type')).toBe('code');
    expect(a.searchParams.get('redirect_uri')).toBe(`${window.location.origin}/auth/callback`);
    expect(a.searchParams.get('scope')).toContain('offline_access');
    expect(a.searchParams.get('code_challenge_method')).toBe('S256');
    expect(a.searchParams.get('state')).not.toBe(b.searchParams.get('state'));
  });

  it('chỉ quay về đường dẫn trong ứng dụng', () => {
    expect(safeReturnPath('/iam/users')).toBe('/iam/users');
    expect(safeReturnPath('//evil.example')).toBe('/');
    expect(safeReturnPath('/\\evil.example')).toBe('/');
    expect(safeReturnPath('https://evil.example')).toBe('/');
    expect(safeReturnPath('/auth/callback?code=x')).toBe('/');
    expect(safeReturnPath(undefined)).toBe('/');
  });
});

describe('oidc – callback', () => {
  it('đổi mã lấy token bằng code_verifier đã lưu, trả về trang định mở', async () => {
    const url = new URL(await buildAuthorizeUrl('/iam/users'));
    const state = url.searchParams.get('state')!;
    const fetchMock = mockTokenEndpoint(200, { access_token: 'at', expires_in: 3600, refresh_token: 'rt', id_token: 'it' });

    const { token, returnPath } = await completeLogin(`?code=abc&state=${state}`);

    expect(returnPath).toBe('/iam/users');
    expect(token).toMatchObject({ accessToken: 'at', refreshToken: 'rt', idToken: 'it' });
    const form = formOf(fetchMock.mock.calls[0]);
    expect(form.get('grant_type')).toBe('authorization_code');
    expect(form.get('code')).toBe('abc');
    // Máy chủ kiểm lại verifier với challenge đã gửi lúc authorize.
    expect(await codeChallenge(form.get('code_verifier')!)).toBe(url.searchParams.get('code_challenge'));
  });

  it('state không khớp hoặc đã dùng → từ chối, không gọi máy chủ', async () => {
    const state = new URL(await buildAuthorizeUrl('/')).searchParams.get('state')!;
    const fetchMock = mockTokenEndpoint(200, { access_token: 'at' });

    await expect(completeLogin('?code=abc&state=khac')).rejects.toMatchObject({ code: 'invalid_state' });
    // Lần thử đầu đã xóa state đang chờ – dùng lại URL cũ cũng bị từ chối.
    await expect(completeLogin(`?code=abc&state=${state}`)).rejects.toMatchObject({ code: 'invalid_state' });
    expect(fetchMock).not.toHaveBeenCalled();
  });

  it('máy chủ trả lỗi (vd. người dùng hủy) → OidcError có mã lỗi', async () => {
    await buildAuthorizeUrl('/');
    await expect(completeLogin('?error=access_denied&error_description=Huy')).rejects.toEqual(new OidcError('Huy', 'access_denied'));
  });
});

describe('oidc – làm mới token', () => {
  it('còn hạn thì dùng luôn, không gọi máy chủ', async () => {
    const fetchMock = mockTokenEndpoint(200, {});
    tokenStore.set({ accessToken: 'at', expiresAt: inMs(10 * 60_000), refreshToken: 'rt' });
    expect(await currentAccessToken()).toBe('at');
    expect(fetchMock).not.toHaveBeenCalled();
  });

  it('sắp hết hạn → một lần làm mới cho nhiều yêu cầu song song, lưu refresh token mới', async () => {
    const fetchMock = mockTokenEndpoint(200, { access_token: 'at2', expires_in: 3600, refresh_token: 'rt2' });
    tokenStore.set({ accessToken: 'at', expiresAt: inMs(10_000), refreshToken: 'rt', idToken: 'it' });

    const results = await Promise.all([currentAccessToken(), currentAccessToken(), currentAccessToken()]);

    expect(results).toEqual(['at2', 'at2', 'at2']);
    expect(fetchMock).toHaveBeenCalledTimes(1);
    expect(formOf(fetchMock.mock.calls[0]).get('refresh_token')).toBe('rt');
    expect(tokenStore.get()).toMatchObject({ accessToken: 'at2', refreshToken: 'rt2', idToken: 'it' });
  });

  it('máy chủ từ chối (tài khoản khóa) → bỏ phiên', async () => {
    mockTokenEndpoint(400, { error: 'invalid_grant', error_description: 'Tài khoản đã bị khóa' });
    tokenStore.set({ accessToken: 'at', expiresAt: inMs(-1000), refreshToken: 'rt' });
    expect(await currentAccessToken()).toBeNull();
    expect(tokenStore.get()).toBeNull();
  });

  it('lỗi mạng khi token cũ còn hạn → dùng tạm token cũ', async () => {
    vi.stubGlobal('fetch', vi.fn().mockRejectedValue(new TypeError('Failed to fetch')));
    tokenStore.set({ accessToken: 'at', expiresAt: inMs(30_000), refreshToken: 'rt' });
    expect(await currentAccessToken()).toBe('at');
    expect(tokenStore.get()?.accessToken).toBe('at');
  });

  it('Dev-Token (không có refresh token) không bị làm mới', async () => {
    const fetchMock = mockTokenEndpoint(200, {});
    tokenStore.set({ accessToken: 'dev', expiresAt: inMs(10_000) });
    expect(await currentAccessToken()).toBe('dev');
    expect(fetchMock).not.toHaveBeenCalled();
  });
});

it('đăng xuất khỏi máy chủ quay về /login của SPA', () => {
  const url = new URL(endSessionUrl('it'));
  expect(url.pathname).toBe('/connect/endsession');
  expect(url.searchParams.get('id_token_hint')).toBe('it');
  expect(url.searchParams.get('post_logout_redirect_uri')).toBe(`${window.location.origin}/login`);
});
