import { expect, test } from '@playwright/test';
import { apiUrl, bearer, devToken } from './helpers';

/**
 * Kiểm lại toàn bộ API đọc (2026-11-28): tài khoản toàn quyền gọi MỌI GET trong OpenAPI trên dữ liệu mẫu.
 * - Không bao giờ 5xx.
 * - GET không tham số bắt buộc → 2xx (ngoại lệ có lý do liệt kê dưới).
 * - GET chi tiết `{id}` dùng ID THẬT lấy từ danh sách cùng tài nguyên → 2xx.
 * Kết quả từng endpoint in ra (annotation) để soát.
 */
const fullUser = process.env.E2E_FULL_USER ?? 'toanquyen';
const FAKE_ID = '00000000-0000-4000-8000-000000000001';

/** GET không tham số được phép không 2xx – lý do nghiệp vụ, không phải lỗi. */
const EXPECTED_NON_2XX: Record<string, string> = {
  'GET /api/v1/My_Profile/Photo': '404 khi nhân viên chưa có ảnh',
  'GET /api/v1/Zalo_OA_Connection': '404 khi chưa kết nối Zalo OA',
  'GET /api/v1/Portal/Me': '403 – chỉ tài khoản cổng khách hàng (Partner)',
  'GET /api/v1/Portal/Customer': '403 – chỉ tài khoản cổng khách hàng (Partner)',
  'GET /api/v1/Portal/Case': '403 – chỉ tài khoản cổng khách hàng (Partner)',
  'GET /api/v1/Attendance/Grid': '400 khi không chọn kỳ công hoặc khoảng ngày (TN-14: kỳ hoặc từ ngày – đến ngày, không bắt buộc riêng tham số nào)',
  'GET /api/v1/Attendance/Grid/File': '400 khi không chọn kỳ công hoặc khoảng ngày (TN-14)',
};

type Param = { in: string; name: string; required?: boolean; schema?: { format?: string; type?: string } };

function firstId(body: unknown): string | undefined {
  const items = Array.isArray(body) ? body : (body as { items?: unknown[] } | null)?.items;
  const first = items?.[0] as Record<string, unknown> | undefined;
  if (!first) return undefined;
  if (typeof first.id === 'string') return first.id;
  for (const v of Object.values(first))
    if (v && typeof v === 'object' && typeof (v as { id?: unknown }).id === 'string') return (v as { id: string }).id;
  return undefined;
}

test('mọi GET: không 5xx, danh sách 2xx, chi tiết với ID thật 2xx', async ({ request }) => {
  test.setTimeout(600_000);
  const headers = bearer(await devToken(request, fullUser));
  const spec = await (await request.get(`${apiUrl}/openapi/v1.json`)).json();
  const paths = Object.entries<{ get?: { parameters?: Param[] } }>(spec.paths).filter(([, ops]) => ops.get);

  const ids = new Map<string, string>(); // tài nguyên (đường dẫn danh sách) → ID thật
  const problems: string[] = [];
  const summary: Record<number, number> = {};
  const fill = (p: Param) => (p.schema?.format === 'uuid' ? FAKE_ID : p.schema?.type === 'integer' ? '1' : p.schema?.type === 'boolean' ? 'false' : '2026-01-01');

  // Lượt 1: GET không tham số đường dẫn.
  for (const [path, ops] of paths.filter(([p]) => !p.includes('{'))) {
    const params = ops.get!.parameters ?? [];
    const required = params.filter((p) => p.in === 'query' && p.required);
    const query = required.map((p) => `${p.name}=${fill(p)}`).join('&');
    const res = await request.get(`${apiUrl}${path}${query ? `?${query}` : ''}`, { headers });
    summary[res.status()] = (summary[res.status()] ?? 0) + 1;
    const key = `GET ${path}`;
    if (res.status() >= 500) problems.push(`${key} → ${res.status()} ${(await res.text()).slice(0, 200)}`);
    // /Portal/*: chỉ tài khoản cổng khách hàng (Partner) gắn người liên hệ – tài khoản nội bộ nhận 403 có chủ đích.
    else if (required.length === 0 && (res.status() < 200 || res.status() >= 300) && !EXPECTED_NON_2XX[key] && !(path.startsWith('/api/v1/Portal/') && res.status() === 403))
      problems.push(`${key} → ${res.status()} ${(await res.text()).slice(0, 200)}`);
    if (res.ok() && (res.headers()['content-type'] ?? '').includes('json')) {
      const id = firstId(await res.json().catch(() => null));
      if (id) ids.set(path, id);
    }
  }

  // Lượt 2: GET có {id} – dùng ID thật của danh sách cùng gốc; tham số khác giả lập (chỉ yêu cầu không 5xx).
  for (const [path, ops] of paths.filter(([p]) => p.includes('{'))) {
    const match = /^(.*?)\/\{(\w+)\}/.exec(path);
    const real = match && match[2] === 'id' ? ids.get(match[1]) : undefined;
    const url = path.replace(/\{(\w+)\}/g, (_, name: string) => (name === 'id' && real ? real : FAKE_ID));
    const required = (ops.get!.parameters ?? []).filter((p) => p.in === 'query' && p.required);
    const query = required.map((p) => `${p.name}=${fill(p)}`).join('&');
    const res = await request.get(`${apiUrl}${url}${query ? `?${query}` : ''}`, { headers });
    summary[res.status()] = (summary[res.status()] ?? 0) + 1;
    const key = `GET ${path}`;
    if (res.status() >= 500) problems.push(`${key} → ${res.status()} ${(await res.text()).slice(0, 200)}`);
    // Chi tiết đúng một tham số id thật, không tham số bắt buộc khác → phải 2xx.
    else if (real && /^[^{}]*\/\{id\}$/.test(path) && required.length === 0 && !res.ok())
      problems.push(`${key} (id thật) → ${res.status()} ${(await res.text()).slice(0, 200)}`);
  }

  test.info().annotations.push({ type: 'Thống kê mã trạng thái', description: JSON.stringify(summary) });
  test.info().annotations.push({ type: 'Danh sách có ID thật', description: String(ids.size) });
  expect(paths.length).toBeGreaterThan(200);
  expect(problems, problems.join('\n')).toEqual([]);
});
