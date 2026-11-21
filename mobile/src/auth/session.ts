import { secureStorage } from '@/lib/secureStorage';

/**
 * Phiên đăng nhập lưu trong kho khóa an toàn của hệ điều hành (Keychain/Keystore) – không dùng AsyncStorage cho token (NFR-SEC-003).
 * Địa chỉ máy chủ, mã công ty và tên đăng nhập được nhớ để điền sẵn lần sau.
 */
export interface StoredSession {
  accessToken: string;
  expiresAt: string;
  /** OIDC (KT-01): làm mới access token khi sắp hết hạn. */
  refreshToken?: string;
  /** OIDC: gợi ý cho đăng xuất khỏi máy chủ. */
  idToken?: string;
}

export interface LoginPrefs {
  server: string;
  companyCode: string;
  loginName: string;
}

const TOKEN = 'ems.session';
const PREFS = 'ems.prefs';
const REFRESH = 'ems.session.refresh';
const ID = 'ems.session.id';

/** Còn dùng được: access token còn hạn, hoặc đã hết hạn nhưng còn refresh token để làm mới. */
export const isValidSession = (s: StoredSession | null, now = Date.now()): s is StoredSession =>
  s !== null && !!s.accessToken && (Date.parse(s.expiresAt) > now || !!s.refreshToken);

const safeGet = (key: string) => secureStorage.getItem(key).catch(() => null);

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
    const base = await readJson<StoredSession>(TOKEN);
    const [refreshToken, idToken] = base ? await Promise.all([safeGet(REFRESH), safeGet(ID)]) : [null, null];
    const s = base ? { ...base, refreshToken: refreshToken ?? undefined, idToken: idToken ?? undefined } : null;
    if (isValidSession(s)) return s;
    if (s) await sessionStore.clear();
    return null;
  },
  // Mỗi token một khóa: kho khóa Android cảnh báo giá trị trên 2 KB, token mã hóa (JWE) của OIDC khá dài.
  async save({ refreshToken, idToken, ...base }: StoredSession): Promise<void> {
    await secureStorage.setItem(TOKEN, JSON.stringify(base));
    await (refreshToken ? secureStorage.setItem(REFRESH, refreshToken) : secureStorage.deleteItem(REFRESH));
    await (idToken ? secureStorage.setItem(ID, idToken) : secureStorage.deleteItem(ID));
  },
  async clear(): Promise<void> {
    await Promise.all([secureStorage.deleteItem(TOKEN), secureStorage.deleteItem(REFRESH), secureStorage.deleteItem(ID)]);
  },
  loadPrefs: () => readJson<LoginPrefs>(PREFS),
  savePrefs: (p: LoginPrefs) => secureStorage.setItem(PREFS, JSON.stringify(p)),
};
