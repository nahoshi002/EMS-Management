import { vi } from '@/i18n/vi';

/** ProblemDetails (RFC 9457) kèm phần mở rộng của tài liệu 03: errorCode, fieldErrors. */
export interface Problem {
  title?: string;
  status?: number;
  detail?: string;
  errorCode?: string;
  fieldErrors?: Record<string, string[]>;
  [extension: string]: unknown;
}

export class ApiError extends Error {
  readonly status: number;
  readonly problem: Problem;

  constructor(status: number, problem: Problem) {
    super(problem.detail ?? problem.title ?? `HTTP ${status}`);
    this.name = 'ApiError';
    this.status = status;
    this.problem = problem;
  }
}

export async function toApiError(response: Response, body?: unknown): Promise<ApiError> {
  let problem: Problem = {};
  if (body !== undefined && body !== null && typeof body === 'object') problem = body as Problem;
  else {
    try {
      const text = await response.clone().text();
      if (text) problem = JSON.parse(text) as Problem;
    } catch {
      /* thân không phải JSON */
    }
  }
  if (!problem.title && !problem.detail) problem = { ...problem, title: `HTTP ${response.status}` };
  return new ApiError(response.status, problem);
}

/** Thông điệp ngắn để hiện cho người dùng (lỗi trường đầu tiên nếu có). */
export function errorMessage(error: unknown): string {
  if (error instanceof ApiError) {
    const { title, detail, fieldErrors } = error.problem;
    const firstField = fieldErrors ? Object.values(fieldErrors).flat()[0] : undefined;
    if (firstField) return firstField;
    if (error.status === 403 && !detail) return vi.errors.forbidden;
    if (detail && title && detail !== title) return `${title}: ${detail}`;
    return detail ?? title ?? vi.errors.unknown;
  }
  if (error instanceof TypeError) return vi.errors.network;
  if (error instanceof Error) return error.message;
  return vi.errors.unknown;
}
