import { describe, expect, it } from 'vitest';
import { ApiError, errorMessage, toApiError, toFormFieldErrors } from './problem';

describe('ProblemDetails', () => {
  it('412 VERSION_MISMATCH là xung đột phiên bản', () => {
    const e = new ApiError(412, { title: 'Phiên bản hồ sơ đã thay đổi', errorCode: 'VERSION_MISMATCH' });
    expect(e.isVersionConflict).toBe(true);
    expect(new ApiError(409, { errorCode: 'DEPARTMENT_DUPLICATE_CODE' }).isVersionConflict).toBe(false);
  });

  it('fieldErrors PascalCase → tên trường camelCase của antd Form', () => {
    const e = new ApiError(400, { fieldErrors: { Code: ['Bắt buộc'], parentDepartmentId: ['Sai'] } });
    expect(toFormFieldErrors(e)).toEqual([
      { name: 'code', errors: ['Bắt buộc'] },
      { name: 'parentDepartmentId', errors: ['Sai'] },
    ]);
    expect(toFormFieldErrors(new Error('x'))).toEqual([]);
  });

  it('thông điệp gộp title và detail', () => {
    const e = new ApiError(422, { title: 'Vi phạm quy tắc nghiệp vụ', detail: 'Phòng ban chưa có trưởng phòng.' });
    expect(errorMessage(e)).toBe('Vi phạm quy tắc nghiệp vụ: Phòng ban chưa có trưởng phòng.');
  });

  it('đọc ProblemDetails từ thân phản hồi JSON', async () => {
    const res = new Response(JSON.stringify({ title: 'Không có quyền', status: 403, errorCode: 'ACCESS_DENIED' }), { status: 403 });
    const e = await toApiError(res);
    expect(e.status).toBe(403);
    expect(e.problem.errorCode).toBe('ACCESS_DENIED');
  });

  it('thân rỗng vẫn có tiêu đề HTTP', async () => {
    const e = await toApiError(new Response(null, { status: 500 }));
    expect(e.message).toBe('HTTP 500');
  });
});
