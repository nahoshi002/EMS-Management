import { describe, expect, it } from 'vitest';
import { tokenStore } from './tokenStore';

describe('tokenStore', () => {
  it('lưu và đọc token còn hạn', () => {
    const token = { accessToken: 'abc', expiresAt: new Date(Date.now() + 60_000).toISOString() };
    tokenStore.set(token);
    expect(tokenStore.get()).toEqual(token);
    tokenStore.clear();
    expect(tokenStore.get()).toBeNull();
  });

  it('token hết hạn bị bỏ', () => {
    tokenStore.set({ accessToken: 'old', expiresAt: new Date(Date.now() - 1000).toISOString() });
    expect(tokenStore.get()).toBeNull();
    expect(sessionStorage.getItem('ems.token')).toBeNull();
  });
});
