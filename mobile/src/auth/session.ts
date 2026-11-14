import { secureStorage } from '@/lib/secureStorage';

/**
 * Phiên đăng nhập lưu trong kho khóa an toàn của hệ điều hành (Keychain/Keystore) – không dùng AsyncStorage cho token (NFR-SEC-003).
 * Địa chỉ máy chủ, mã công ty và tên đăng nhập được nhớ để điền sẵn lần sau.
 */
export interface StoredSession {
  accessToken: string;
  expiresAt: string;
}

export interface LoginPrefs {
  server: string;
  companyCode: string;
  loginName: string;
}

const TOKEN = 'ems.session';
const PREFS = 'ems.prefs';

export const isValidSession = (s: StoredSession | null, now = Date.now()): s is StoredSession =>
  s !== null && !!s.accessToken && Date.parse(s.expiresAt) > now;

async function readJson<T>(key: string): Promise<T | null> {
  try {
    const raw = await secureStorage.getItem(key);
    return raw ? (JSON.parse(raw) as T) : null;
  } catch {
    return null;
  }
}

export const sessionStore = {
  async load(): Promise<StoredSession | null> {
    const s = await readJson<StoredSession>(TOKEN);
    if (isValidSession(s)) return s;
    if (s) await secureStorage.deleteItem(TOKEN);
    return null;
  },
  save: (s: StoredSession) => secureStorage.setItem(TOKEN, JSON.stringify(s)),
  clear: () => secureStorage.deleteItem(TOKEN),
  loadPrefs: () => readJson<LoginPrefs>(PREFS),
  savePrefs: (p: LoginPrefs) => secureStorage.setItem(PREFS, JSON.stringify(p)),
};
