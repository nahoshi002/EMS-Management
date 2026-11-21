import * as AuthSession from 'expo-auth-session';
import { configureApi } from '@/api/client';
import { createTokenSource, OidcLoginError, signInWithBrowser, toSession } from '@/auth/oidc';
import { isValidSession, sessionStore, type StoredSession } from '@/auth/session';

/** KT-01: đăng nhập OIDC của app (expo-auth-session được giả lập trong jest.setup.ts). */
const mocked = AuthSession as unknown as { AuthRequest: jest.Mock; exchangeCodeAsync: jest.Mock; refreshAsync: jest.Mock };
const inMs = (ms: number) => new Date(Date.now() + ms).toISOString();
const tokenResponse = (accessToken: string, extra: object = {}) => ({ accessToken, expiresIn: 3600, issuedAt: Math.floor(Date.now() / 1000), ...extra });

function prompt(result: object) {
  const promptAsync = jest.fn(async () => result);
  mocked.AuthRequest.mockImplementation((config: object) => ({ ...config, codeVerifier: 'verifier-1', promptAsync }));
  return promptAsync;
}

beforeEach(() => {
  mocked.AuthRequest.mockReset();
  mocked.exchangeCodeAsync.mockReset();
  mocked.refreshAsync.mockReset();
  configureApi('', null);
});

describe('đăng nhập qua trình duyệt', () => {
  it('mã ủy quyền + PKCE với client ems-mobile, đổi mã tại /connect/token của máy chủ đã nhập', async () => {
    const promptAsync = prompt({ type: 'success', params: { code: 'code-1' } });
    mocked.exchangeCodeAsync.mockResolvedValue(tokenResponse('at', { refreshToken: 'rt', idToken: 'it' }));

    const session = await signInWithBrowser('192.168.1.10:5080/');

    expect(mocked.AuthRequest).toHaveBeenCalledWith(expect.objectContaining({
      clientId: 'ems-mobile', usePKCE: true, responseType: 'code', redirectUri: 'emsnah://auth/callback',
      scopes: ['openid', 'profile', 'offline_access'],
    }));
    expect(promptAsync).toHaveBeenCalledWith(expect.objectContaining({ authorizationEndpoint: 'http://192.168.1.10:5080/connect/authorize' }));
    expect(mocked.exchangeCodeAsync).toHaveBeenCalledWith(
      { clientId: 'ems-mobile', code: 'code-1', redirectUri: 'emsnah://auth/callback', extraParams: { code_verifier: 'verifier-1' } },
      expect.objectContaining({ tokenEndpoint: 'http://192.168.1.10:5080/connect/token' }),
    );
    expect(session).toMatchObject({ accessToken: 'at', refreshToken: 'rt', idToken: 'it' });
    expect(Date.parse(session!.expiresAt) - Date.now()).toBeGreaterThan(3_500_000);
  });

  it('người dùng đóng trình duyệt → không đăng nhập, không phải lỗi', async () => {
    prompt({ type: 'dismiss' });
    expect(await signInWithBrowser('http://ems')).toBeNull();
    prompt({ type: 'cancel' });
    expect(await signInWithBrowser('http://ems')).toBeNull();
    expect(mocked.exchangeCodeAsync).not.toHaveBeenCalled();
  });

  it('máy chủ trả lỗi → OidcLoginError', async () => {
    prompt({ type: 'error', error: { code: 'access_denied', description: 'Bị từ chối' }, params: {} });
    await expect(signInWithBrowser('http://ems')).rejects.toEqual(new OidcLoginError('Bị từ chối'));
  });
});

describe('làm mới token', () => {
  const persist = jest.fn(async (_: StoredSession | null) => undefined);
  beforeEach(() => persist.mockClear());

  it('còn hạn → dùng luôn', async () => {
    const source = createTokenSource('http://ems', { accessToken: 'at', expiresAt: inMs(600_000), refreshToken: 'rt' }, persist);
    expect(await source()).toBe('at');
    expect(mocked.refreshAsync).not.toHaveBeenCalled();
  });

  it('sắp hết hạn → một lần làm mới cho nhiều yêu cầu song song, lưu refresh token mới vào kho khóa', async () => {
    mocked.refreshAsync.mockResolvedValue(tokenResponse('at2', { refreshToken: 'rt2' }));
    const source = createTokenSource('http://ems', { accessToken: 'at', expiresAt: inMs(10_000), refreshToken: 'rt', idToken: 'it' }, persist);

    expect(await Promise.all([source(), source(), source()])).toEqual(['at2', 'at2', 'at2']);
    expect(mocked.refreshAsync).toHaveBeenCalledTimes(1);
    expect(mocked.refreshAsync).toHaveBeenCalledWith({ clientId: 'ems-mobile', refreshToken: 'rt' }, expect.objectContaining({ tokenEndpoint: 'http://ems/connect/token' }));
    expect(persist).toHaveBeenCalledWith(expect.objectContaining({ accessToken: 'at2', refreshToken: 'rt2', idToken: 'it' }));
    expect(await source()).toBe('at2'); // token mới còn hạn → không làm mới nữa
    expect(mocked.refreshAsync).toHaveBeenCalledTimes(1);
  });

  it('máy chủ từ chối (tài khoản bị khóa) → bỏ phiên', async () => {
    mocked.refreshAsync.mockRejectedValue(new AuthSession.TokenError({ error: 'invalid_grant' } as never));
    const source = createTokenSource('http://ems', { accessToken: 'at', expiresAt: inMs(-1000), refreshToken: 'rt' }, persist);
    expect(await source()).toBeNull();
    expect(persist).toHaveBeenCalledWith(null);
    expect(await source()).toBeNull();
  });

  it('mất mạng khi token cũ còn hạn → dùng tạm token cũ, không xóa phiên', async () => {
    mocked.refreshAsync.mockRejectedValue(new TypeError('Network request failed'));
    const source = createTokenSource('http://ems', { accessToken: 'at', expiresAt: inMs(30_000), refreshToken: 'rt' }, persist);
    expect(await source()).toBe('at');
    expect(persist).not.toHaveBeenCalled();
  });
});

describe('kho phiên', () => {
  it('lưu từng token một khóa và đọc lại đủ; hết hạn nhưng còn refresh token vẫn dùng được', async () => {
    const session = { accessToken: 'at', expiresAt: inMs(-1000), refreshToken: 'r'.repeat(1800), idToken: 'i'.repeat(1500) };
    await sessionStore.save(session);
    expect(await sessionStore.load()).toEqual(session);
    expect(isValidSession({ accessToken: 'at', expiresAt: inMs(-1000) })).toBe(false);
    await sessionStore.clear();
    expect(await sessionStore.load()).toBeNull();
  });

  it('expiresAt tính từ issuedAt + expiresIn của máy chủ', () => {
    expect(toSession({ accessToken: 'a', issuedAt: 1_800_000_000, expiresIn: 3600 } as AuthSession.TokenResponse).expiresAt)
      .toBe(new Date((1_800_000_000 + 3600) * 1000).toISOString());
  });
});
