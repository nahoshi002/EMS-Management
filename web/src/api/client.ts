import createClient, { type Middleware } from 'openapi-fetch';
import { currentAccessToken } from '@/auth/oidc';
import { language } from '@/i18n';
import { toApiError } from './problem';
import type { components, paths } from './schema';

export type Schemas = components['schemas'];

/** Gọi cùng origin: Vite proxy /api → Ems.Api khi phát triển; reverse proxy khi triển khai. URL tuyệt đối để Request hợp lệ ở mọi môi trường. */
export const API_BASE = typeof window !== 'undefined' ? window.location.origin : '';

type UnauthorizedListener = () => void;
const unauthorizedListeners = new Set<UnauthorizedListener>();

/** Đăng ký nhận sự kiện 401 (token hết hạn/thu hồi) để đưa người dùng về trang đăng nhập. */
export function onUnauthorized(listener: UnauthorizedListener): () => void {
  unauthorizedListeners.add(listener);
  return () => unauthorizedListeners.delete(listener);
}

/** Gắn access token (OIDC: tự làm mới bằng refresh token khi sắp hết hạn – KT-01). */
async function authHeaders(headers: Headers): Promise<void> {
  // Đa ngôn ngữ (ADR-0013): lỗi/nhãn từ máy chủ theo ngôn ngữ người dùng.
  if (!headers.has('Accept-Language')) headers.set('Accept-Language', language);
  const token = await currentAccessToken();
  if (token) headers.set('Authorization', `Bearer ${token}`);
}

const authMiddleware: Middleware = {
  async onRequest({ request }) {
    await authHeaders(request.headers);
    return request;
  },
  onResponse({ response, request }) {
    if (response.status === 401 && !request.url.includes('/Auth/')) {
      unauthorizedListeners.forEach((l) => l());
    }
    return response;
  },
};

export const api = createClient<paths>({ baseUrl: API_BASE });
api.use(authMiddleware);

/** Header If-Match từ Row_Version của DTO (API trả ETag = "rowVersion"). */
export function ifMatch(rowVersion: string): { 'If-Match': string } {
  return { 'If-Match': `"${rowVersion}"` };
}

interface FetchResult<T> {
  data?: T;
  error?: unknown;
  response: Response;
}

/** Trả data hoặc ném ApiError (ProblemDetails) để TanStack Query/Form xử lý thống nhất. */
export async function unwrap<T>(promise: Promise<FetchResult<T>>): Promise<T> {
  const { data, error, response } = await promise;
  if (!response.ok || error !== undefined) throw await toApiError(response, error);
  return data as T;
}

/** fetch thô (multipart, tải tệp) dùng chung token và xử lý lỗi. */
export async function rawFetch(path: string, init: RequestInit = {}): Promise<Response> {
  const headers = new Headers(init.headers);
  await authHeaders(headers);
  const response = await fetch(`${API_BASE}${path}`, { ...init, headers });
  if (response.status === 401) unauthorizedListeners.forEach((l) => l());
  if (!response.ok) throw await toApiError(response);
  return response;
}

/** Tải tệp về máy: lấy tên tệp từ Content-Disposition. */
export async function downloadFile(path: string, fallbackName: string): Promise<void> {
  const response = await rawFetch(path);
  const blob = await response.blob();
  const disposition = response.headers.get('Content-Disposition') ?? '';
  const match = /filename\*=UTF-8''([^;]+)|filename="?([^";]+)"?/i.exec(disposition);
  const name = match ? decodeURIComponent(match[1] ?? match[2] ?? fallbackName) : fallbackName;
  const url = URL.createObjectURL(blob);
  const a = document.createElement('a');
  a.href = url;
  a.download = name;
  document.body.appendChild(a);
  a.click();
  a.remove();
  URL.revokeObjectURL(url);
}
