import * as SecureStore from 'expo-secure-store';
import { Platform } from 'react-native';

/**
 * Kho khóa của app: Keychain/Keystore trên điện thoại (expo-secure-store). Bản web (chỉ để xem thử giao diện qua react-native-web) không có kho khóa
 * → dùng sessionStorage của tab (đóng tab là mất phiên, như web chính).
 */
const web = Platform.OS === 'web';

export const secureStorage = {
  async getItem(key: string): Promise<string | null> {
    if (!web) return SecureStore.getItemAsync(key);
    try {
      return globalThis.sessionStorage?.getItem(key) ?? null;
    } catch {
      return null;
    }
  },
  async setItem(key: string, value: string): Promise<void> {
    if (!web) return SecureStore.setItemAsync(key, value);
    try {
      globalThis.sessionStorage?.setItem(key, value);
    } catch {
      /* trình duyệt chặn lưu trữ */
    }
  },
  async deleteItem(key: string): Promise<void> {
    if (!web) return SecureStore.deleteItemAsync(key);
    try {
      globalThis.sessionStorage?.removeItem(key);
    } catch {
      /* bỏ qua */
    }
  },
};
