import { Platform } from 'react-native';
import { api, authHeader, currentServer, unwrap, type Schemas } from '@/api/client';
import { toApiError } from '@/api/problem';
import { language } from '@/i18n';
import type { PunchRequest, PunchResult } from './punch';

/**
 * Chấm công khuôn mặt (bước 5 – chủ dự án chốt 2026-12-06): so khớp trên máy chủ EMS; app chỉ chụp ảnh camera trước và gửi kèm lượt chấm.
 * Không khớp / chưa đăng ký / không qua thử thách → lượt chờ duyệt, không chặn. Dùng chung cho Android và iOS (expo-camera).
 */
export type FaceStatus = Schemas['MyFaceStatusDto'];
export type FaceChallenge = Schemas['FaceChallengeView'];

/** Ảnh đã chụp: đường dẫn tệp trên máy (iOS/Android) hoặc data/blob URL (bản xem thử web). */
export interface Photo {
  uri: string;
}

export const getFaceStatus = () => unwrap(api.GET('/api/v1/Face_Profile/Mine'));

export const issueChallenge = (purpose: 'Enroll' | 'Punch') => unwrap(api.POST('/api/v1/Face_Profile/Challenge', { body: { purpose } }));

export const giveConsent = (textVersion: string, deviceInfo: string) =>
  unwrap(api.POST('/api/v1/Face_Profile/Consent', { body: { textVersion, deviceInfo } }));

export const withdrawConsent = (deviceInfo: string) => unwrap(api.POST('/api/v1/Face_Profile/Consent/Withdraw', { body: { deviceInfo } }));

/**
 * Thêm ảnh vào FormData: trên điện thoại React Native nhận { uri, name, type } (đọc tệp gốc, không nạp vào bộ nhớ JS); bản web cần Blob thật.
 */
export async function appendPhoto(form: FormData, field: string, photo: Photo, fileName = `${field}.jpg`): Promise<void> {
  if (Platform.OS === 'web') {
    const blob = await (await fetch(photo.uri)).blob();
    form.append(field, blob, fileName);
    return;
  }
  form.append(field, { uri: photo.uri, name: fileName, type: 'image/jpeg' } as unknown as Blob);
}

/** Gửi multipart kèm token và ngôn ngữ (openapi-fetch không dựng FormData có tệp gốc của React Native). */
export async function postForm<T>(path: string, form: FormData): Promise<T> {
  const response = await globalThis.fetch(`${currentServer()}${path}`, {
    method: 'POST',
    headers: { ...(await authHeader()), Accept: 'application/json', 'Accept-Language': language },
    body: form,
  });
  if (!response.ok) throw await toApiError(response);
  return (await response.json()) as T;
}

/** Đăng ký mẫu: ảnh nhìn thẳng, ảnh quay đầu theo thử thách, ảnh nhìn thẳng lần hai. */
export async function enrollFace(nonce: string, photos: [Photo, Photo, Photo]): Promise<FaceStatus> {
  const form = new FormData();
  form.append('nonce', nonce);
  await appendPhoto(form, 'front', photos[0]);
  await appendPhoto(form, 'turn', photos[1]);
  await appendPhoto(form, 'front2', photos[2]);
  return postForm<FaceStatus>('/api/v1/Face_Profile/Enroll', form);
}

/**
 * Chấm công kèm ảnh: cùng các trường vị trí như lượt GPS + mã thử thách + ảnh thẳng (+ ảnh quay đầu). Lượt có ảnh không giữ lại để gửi lại khi mất mạng
 * (ảnh sinh trắc không lưu trên máy) – người dùng chấm lại.
 */
export async function sendFacePunch(request: PunchRequest, nonce: string | null, front: Photo, turn: Photo | null): Promise<PunchResult> {
  const form = new FormData();
  form.append('clientEventId', request.clientEventId);
  if (request.clientTime) form.append('clientTime', request.clientTime);
  if (request.latitude != null) form.append('latitude', String(request.latitude));
  if (request.longitude != null) form.append('longitude', String(request.longitude));
  if (request.accuracyMeters != null) form.append('accuracyMeters', String(request.accuracyMeters));
  form.append('isMocked', String(request.isMocked));
  if (request.deviceInfo) form.append('deviceInfo', request.deviceInfo);
  if (nonce) form.append('nonce', nonce);
  await appendPhoto(form, 'front', front);
  if (turn) await appendPhoto(form, 'turn', turn);
  return postForm<PunchResult>('/api/v1/Mobile_Punch/With_Face', form);
}
