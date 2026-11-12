import { api, unwrap } from '@/api/client';
import type { StoredToken } from './tokenStore';

/**
 * Lớp đăng nhập thay thế được: hiện dùng Dev-Token (chỉ Development); khi chốt KT-01 sẽ thêm OidcAuthProvider
 * (Authorization Code + PKCE) mà không đổi phần còn lại của ứng dụng.
 */
export interface AuthProvider {
  readonly kind: 'dev-token' | 'oidc';
  login(credentials: DevTokenCredentials): Promise<StoredToken>;
}

export interface DevTokenCredentials {
  companyCode: string;
  loginName: string;
}

export const devTokenProvider: AuthProvider = {
  kind: 'dev-token',
  async login({ companyCode, loginName }) {
    const res = await unwrap(
      api.POST('/api/v1/Auth/Dev-Token', { body: { companyCode: companyCode.trim(), loginName: loginName.trim() } }),
    );
    return { accessToken: res.accessToken, expiresAt: res.expiresAt };
  },
};

export const authProvider: AuthProvider = devTokenProvider;
