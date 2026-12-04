import createClient, { type Client, type Middleware } from 'openapi-fetch';
import { language } from '@/i18n';
import { toApiError } from './problem';
import type { components, paths } from './schema';

export type Schemas = components['schemas'];

/**
 * Máy khách API sinh từ OpenAPI (giống web). Địa chỉ máy chủ do người dùng nhập ở màn hình đăng nhập (mạng bệnh viện), nên client được tạo lại khi đổi
 * địa chỉ. fetch được gọi muộn qua globalThis để kiểm thử thay được.
 */
let baseUrl = '';
/** Nguồn access token: Dev-Token cố định, hoặc OIDC tự làm mới bằng refresh token khi sắp hết hạn (KT-01). */
export type TokenSource = () => Promise<string | null>;
let tokenSource: TokenSource | null = null;
const unauthorized = new Set<() => void>();

export function onUnauthorized(listener: () => void): () => void {
  unauthorized.add(listener);
  return () => unauthorized.delete(listener);
}

const auth: Middleware = {
  async onRequest({ request }) {
    // Đa ngôn ngữ (ADR-0013): lỗi/nhãn từ máy chủ theo ngôn ngữ người dùng.
    if (!request.headers.has('Accept-Language')) request.headers.set('Accept-Language', language);
    const token = tokenSource ? await tokenSource() : null;
    if (token) request.headers.set('Authorization', `Bearer ${token}`);
    return request;
  },
  onResponse({ request, response }) {
    if (response.status === 401 && !request.url.includes('/Auth/')) unauthorized.forEach((l) => l());
    return response;
  },
};

function make(url: string): Client<paths> {
  const client = createClient<paths>({ baseUrl: url, fetch: (request: Request) => globalThis.fetch(request) });
  client.use(auth);
  return client;
}

export let api: Client<paths> = make(baseUrl);

/** Chuẩn hóa địa chỉ máy chủ: bỏ dấu "/" cuối, thêm http:// nếu thiếu. */
export function normalizeServerUrl(url: string): string {
  const trimmed = url.trim().replace(/\/+$/, '');
  if (!trimmed) return '';
  return /^https?:\/\//i.test(trimmed) ? trimmed : `http://${trimmed}`;
}

export function configureApi(server: string, token: string | TokenSource | null): void {
  const next = normalizeServerUrl(server);
  if (next !== baseUrl) {
    baseUrl = next;
    api = make(baseUrl);
  }
  tokenSource = typeof token === 'string' ? async () => token : token;
}

export function currentServer(): string {
  return baseUrl;
}

/** Header xác thực cho tải tệp ngoài openapi-fetch (expo-file-system). */
export async function authHeader(): Promise<Record<string, string>> {
  const token = tokenSource ? await tokenSource() : null;
  return token ? { Authorization: `Bearer ${token}` } : {};
}

/** Header If-Match từ Row_Version của DTO. */
export function ifMatch(rowVersion: string): { 'If-Match': string } {
  return { 'If-Match': `"${rowVersion}"` };
}

interface FetchResult<T> {
  data?: T;
  error?: unknown;
  response: Response;
}

/** Trả data hoặc ném ApiError (ProblemDetails). */
export async function unwrap<T>(promise: Promise<FetchResult<T>>): Promise<T> {
  const { data, error, response } = await promise;
  if (!response.ok || error !== undefined) throw await toApiError(response, error);
  return data as T;
}
