/**
 * Token truy cập: giữ trong bộ nhớ và sessionStorage (đóng tab là mất; không dùng cookie nên không cần chống CSRF).
 * sessionStorage có thể bị chặn (chế độ riêng tư) – khi đó phiên chỉ sống trong bộ nhớ.
 */
export interface StoredToken {
  accessToken: string;
  expiresAt: string;
}

const KEY = 'ems.token';
let memory: StoredToken | null = null;

const isValid = (t: StoredToken | null): t is StoredToken =>
  t !== null && !!t.accessToken && Date.parse(t.expiresAt) > Date.now();

export const tokenStore = {
  get(): StoredToken | null {
    if (isValid(memory)) return memory;
    try {
      const raw = sessionStorage.getItem(KEY);
      const stored = raw ? (JSON.parse(raw) as StoredToken) : null;
      if (isValid(stored)) return (memory = stored);
      if (raw) sessionStorage.removeItem(KEY);
    } catch {
      /* storage bị chặn hoặc dữ liệu hỏng */
    }
    return null;
  },
  set(token: StoredToken): void {
    memory = token;
    try {
      sessionStorage.setItem(KEY, JSON.stringify(token));
    } catch {
      /* chỉ giữ trong bộ nhớ */
    }
  },
  clear(): void {
    memory = null;
    try {
      sessionStorage.removeItem(KEY);
    } catch {
      /* bỏ qua */
    }
  },
};
