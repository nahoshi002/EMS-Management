import createClient, { type Middleware } from 'openapi-fetch';
import { tokenStore } from '@/auth/tokenStore';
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

function authHeaders(headers: Headers): void {
  const token = tokenStore.get();
  if (token) headers.set('Authorization', `Bearer ${token.accessToken}`);
}

const authMiddleware: Middleware = {
  onRequest({ request }) {
    authHeaders(request.headers);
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
  authHeaders(headers);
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
