import { api, unwrap } from '@/api/client';
import type { StoredToken } from './tokenStore';

/**
 * KT-01: cách đăng nhập của bản web.
 * - 'oidc': máy chủ đăng nhập EMS (Authorization Code + PKCE, xem ./oidc.ts) – mặc định của bản build triển khai.
 * - 'dev-token': đăng nhập nhanh bằng mã công ty + tên đăng nhập, API chỉ bật ở Development – mặc định khi `vite dev`;
 *   trang đăng nhập vẫn có nút OIDC để thử luồng thật.
 */
export type AuthMode = 'dev-token' | 'oidc';

export const authMode: AuthMode = import.meta.env.VITE_AUTH_MODE ?? (import.meta.env.DEV ? 'dev-token' : 'oidc');

export interface DevTokenCredentials {
  companyCode: string;
  loginName: string;
}

export async function devTokenLogin({ companyCode, loginName }: DevTokenCredentials): Promise<StoredToken> {
  const res = await unwrap(
    api.POST('/api/v1/Auth/Dev-Token', { body: { companyCode: companyCode.trim(), loginName: loginName.trim() } }),
  );
  return { accessToken: res.accessToken, expiresAt: res.expiresAt };
}
