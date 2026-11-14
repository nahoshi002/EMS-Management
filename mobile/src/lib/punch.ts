import * as Crypto from 'expo-crypto';
import * as Device from 'expo-device';
import * as Location from 'expo-location';
import * as SecureStore from 'expo-secure-store';
import { Platform } from 'react-native';
import { api, unwrap, type Schemas } from '@/api/client';

// Chấm công GPS (KT-05 / GĐ 7, chốt 2026-11-14): app gửi vị trí, máy chủ đối chiếu vùng. Ngoài vùng/vị trí giả/không có vị trí vẫn ghi nhận nhưng chờ duyệt,
// nên app KHÔNG chặn khi không lấy được vị trí – chỉ báo trước cho người dùng. Mỗi lượt có mã riêng (UUID): mất mạng thì giữ lại và gửi lại đúng mã,
// máy chủ không tạo lượt thứ hai.

export type PunchRequest = Schemas['MobilePunchRequest'];
export type PunchResult = Schemas['MobilePunchViewDto'];

const PENDING_KEY = 'ems.pendingPunch';

export interface LocationReading {
  latitude: number | null;
  longitude: number | null;
  accuracy: number | null;
  mocked: boolean;
  /** Lý do không có vị trí (người dùng từ chối quyền, tắt định vị…). */
  problem: 'denied' | 'unavailable' | null;
}

export async function readLocation(): Promise<LocationReading> {
  try {
    const permission = await Location.requestForegroundPermissionsAsync();
    if (!permission.granted) return { latitude: null, longitude: null, accuracy: null, mocked: false, problem: 'denied' };
    const position = await Location.getCurrentPositionAsync({ accuracy: Location.Accuracy.High });
    return {
      latitude: position.coords.latitude,
      longitude: position.coords.longitude,
      accuracy: position.coords.accuracy,
      mocked: position.mocked === true,
      problem: null,
    };
  } catch {
    return { latitude: null, longitude: null, accuracy: null, mocked: false, problem: 'unavailable' };
  }
}

const round6 = (v: number) => Math.round(v * 1_000_000) / 1_000_000;

export function buildPunchRequest(reading: LocationReading, clientEventId: string, now: Date, deviceInfo: string | null): PunchRequest {
  return {
    clientEventId,
    clientTime: now.toISOString(),
    latitude: reading.latitude === null ? null : round6(reading.latitude),
    longitude: reading.longitude === null ? null : round6(reading.longitude),
    accuracyMeters: reading.accuracy === null ? null : Math.round(reading.accuracy),
    isMocked: reading.mocked,
    deviceInfo,
  };
}

export function deviceInfo(): string {
  return `${Platform.OS} ${Platform.Version ?? ''} / ${Device.modelName ?? 'unknown'}`.trim().slice(0, 200);
}

/** Gửi lượt; lỗi mạng → giữ lượt để gửi lại (cùng mã). Lỗi nghiệp vụ (4xx) → ném lỗi, không giữ. */
export async function sendPunch(request: PunchRequest): Promise<PunchResult> {
  try {
    const result = await unwrap(api.POST('/api/v1/Mobile_Punch', { body: request }));
    await SecureStore.deleteItemAsync(PENDING_KEY);
    return result;
  } catch (error) {
    if (error instanceof TypeError) await SecureStore.setItemAsync(PENDING_KEY, JSON.stringify(request));
    throw error;
  }
}

export async function punchNow(): Promise<{ result: PunchResult; reading: LocationReading }> {
  const reading = await readLocation();
  const request = buildPunchRequest(reading, Crypto.randomUUID(), new Date(), deviceInfo());
  return { result: await sendPunch(request), reading };
}

/** Lượt đang chờ gửi lại (mất mạng lần trước). */
export async function pendingPunch(): Promise<PunchRequest | null> {
  try {
    const raw = await SecureStore.getItemAsync(PENDING_KEY);
    return raw ? (JSON.parse(raw) as PunchRequest) : null;
  } catch {
    return null;
  }
}
