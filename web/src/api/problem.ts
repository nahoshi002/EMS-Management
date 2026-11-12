import { vi } from '@/i18n/vi';

/** ProblemDetails (RFC 9457) kèm phần mở rộng của tài liệu 03: errorCode, fieldErrors, correlationId, traceId. */
export interface Problem {
  type?: string;
  title?: string;
  status?: number;
  detail?: string;
  instance?: string;
  errorCode?: string;
  fieldErrors?: Record<string, string[]>;
  correlationId?: string;
  traceId?: string;
  /** Phần mở rộng riêng của từng API (vd. eligibility khi thiết bị không đủ điều kiện). */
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

  /** 412 VERSION_MISMATCH: If-Match không khớp Row_Version hiện tại (BR-DATA-02). */
  get isVersionConflict(): boolean {
    return this.status === 412 || this.problem.errorCode === 'VERSION_MISMATCH';
  }

  get fieldErrors(): Record<string, string[]> {
    return this.problem.fieldErrors ?? {};
  }
}

export async function toApiError(response: Response, body?: unknown): Promise<ApiError> {
  let problem: Problem = {};
  if (body !== undefined && body !== null && typeof body === 'object') {
    problem = body as Problem;
  } else {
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

/** Thông điệp ngắn gọn để hiện cho người dùng. */
export function errorMessage(error: unknown): string {
  if (error instanceof ApiError) {
    const { title, detail } = error.problem;
    if (detail && title && detail !== title) return `${title}: ${detail}`;
    return detail ?? title ?? vi.errors.unknown;
  }
  if (error instanceof TypeError) return vi.errors.network;
  if (error instanceof Error) return error.message;
  return vi.errors.unknown;
}

/** Chuyển fieldErrors của máy chủ thành lỗi trường của antd Form (khóa theo camelCase). */
export function toFormFieldErrors(error: unknown): { name: string; errors: string[] }[] {
  if (!(error instanceof ApiError)) return [];
  return Object.entries(error.fieldErrors).map(([key, errors]) => ({
    name: key.length > 0 ? key[0].toLowerCase() + key.slice(1) : key,
    errors,
  }));
}
