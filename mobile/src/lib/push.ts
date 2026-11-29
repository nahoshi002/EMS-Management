import Constants from 'expo-constants';
import * as Device from 'expo-device';
import * as Notifications from 'expo-notifications';
import { secureStorage } from '@/lib/secureStorage';
import { Platform } from 'react-native';
import { api, unwrap } from '@/api/client';

// Thông báo đẩy (KT-05 / GĐ 7, chốt 2026-11-14): Expo Push. Máy chủ chỉ đẩy câu chung "Bạn có N thông báo mới"; mở app để xem chi tiết theo quyền.
// Đẩy từ xa cần bản build (development/production build) có projectId EAS; Expo Go trên Android không nhận được – khi đó bỏ qua, app vẫn chạy.

const TOKEN_KEY = 'ems.pushToken';

Notifications.setNotificationHandler({
  handleNotification: async () => ({ shouldShowBanner: true, shouldShowList: true, shouldPlaySound: true, shouldSetBadge: true }),
});

export type PushRegistration = 'registered' | 'denied' | 'unsupported';

/** Xin quyền thông báo, lấy Expo push token và đăng ký với máy chủ cho tài khoản đang đăng nhập. Không bao giờ ném lỗi. */
export async function registerForPush(): Promise<PushRegistration> {
  try {
    if (!Device.isDevice) return 'unsupported';
    if (Platform.OS === 'android') {
      await Notifications.setNotificationChannelAsync('default', { name: 'EMS', importance: Notifications.AndroidImportance.HIGH });
    }
    let { granted } = await Notifications.getPermissionsAsync();
    if (!granted) granted = (await Notifications.requestPermissionsAsync()).granted;
    if (!granted) return 'denied';
    const projectId = Constants?.expoConfig?.extra?.eas?.projectId ?? Constants?.easConfig?.projectId;
    if (!projectId) return 'unsupported';
    const token = (await Notifications.getExpoPushTokenAsync({ projectId })).data;
    await unwrap(api.POST('/api/v1/Mobile_Device/Register', {
      body: { pushToken: token, platform: Platform.OS === 'ios' ? 'Ios' : 'Android', deviceName: Device.modelName ?? null },
    }));
    await secureStorage.setItem(TOKEN_KEY, token);
    return 'registered';
  } catch {
    return 'unsupported';
  }
}

/** Đăng xuất: báo máy chủ ngừng đẩy tới máy này. */
export async function unregisterPush(): Promise<void> {
  try {
    const token = await secureStorage.getItem(TOKEN_KEY);
    if (!token) return;
    await unwrap(api.POST('/api/v1/Mobile_Device/Unregister', { body: { pushToken: token } }));
    await secureStorage.deleteItem(TOKEN_KEY);
  } catch {
    /* mất mạng: máy chủ sẽ ngừng khi Expo báo token hết hiệu lực */
  }
}

/**
 * Nghe thông báo đẩy khi app đang mở (2026-11-29): nhận được → onReceive (làm mới danh sách / số chưa đọc ngay, không chờ lần hỏi mỗi phút);
 * người dùng chạm vào thông báo → onOpen (mở màn Thông báo). Trả hàm hủy. Bản web xem thử không có push → không làm gì.
 */
export function subscribePush(onReceive: () => void, onOpen: () => void): () => void {
  if (Platform.OS === 'web') return () => {};
  try {
    const received = Notifications.addNotificationReceivedListener(() => onReceive());
    const response = Notifications.addNotificationResponseReceivedListener(() => {
      onReceive();
      onOpen();
    });
    return () => {
      received.remove();
      response.remove();
    };
  } catch {
    return () => {};
  }
}

/** Cập nhật số trên biểu tượng app theo số thông báo chưa đọc. */
export async function setBadge(count: number): Promise<void> {
  try {
    await Notifications.setBadgeCountAsync(Math.max(0, count));
  } catch {
    /* launcher không hỗ trợ */
  }
}
