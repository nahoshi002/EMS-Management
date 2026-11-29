import { useQuery } from '@tanstack/react-query';
import { useMemo } from 'react';
import { api, unwrap } from '@/api/client';
import { addDays, todayVn } from '@/lib/dates';

/**
 * Tên ca từ danh mục ca (GET /Work_Shift – cần quyền xem danh mục ca; không có quyền thì trả chuỗi rỗng và màn chỉ hiện ngày).
 * Trả hàm id → "MÃ · 07:00–15:00".
 */
export function useShiftNames(enabled: boolean): (id: string) => string {
  const workShifts = useQuery({
    queryKey: ['workShifts'],
    queryFn: () => unwrap(api.GET('/api/v1/Work_Shift', { params: { query: { Page_Size: 200 } } })),
    enabled,
    retry: false,
    staleTime: 10 * 60_000,
  });
  const byId = useMemo(() => new Map((workShifts.data?.items ?? []).map((w) => [w.id, w])), [workShifts.data]);
  return (id: string) => {
    const s = byId.get(id);
    return s ? `${s.code} · ${s.startTime.slice(0, 5)}–${s.endTime.slice(0, 5)}` : '';
  };
}

/** Số ngày lịch ca tải sẵn (hôm nay → +45): đủ cho Trang chủ (hôm nay), Chấm công (14 ngày) và Đổi ca (45 ngày tới). */
export const MY_SHIFT_DAYS = 45;

/**
 * Lịch ca của tôi – MỘT truy vấn dùng chung cho Trang chủ / Chấm công / Đổi ca (tối ưu 2026-11-29: trước đây mỗi màn một khoảng ngày, 3 lần gọi).
 * Sắp theo ngày. Đổi ca xong làm mới bằng invalidate ['myShifts'].
 */
export function useMyShifts(employeeId: string | null | undefined, enabled = true) {
  const today = todayVn();
  const query = useQuery({
    queryKey: ['myShifts', today],
    queryFn: () => unwrap(api.GET('/api/v1/Shift_Assignment', { params: { query: { Employee_ID: employeeId!, From: today, To: addDays(today, MY_SHIFT_DAYS) } } })),
    enabled: enabled && !!employeeId,
    select: (rows) => [...rows].sort((a, b) => a.workDate.localeCompare(b.workDate)),
  });
  return { ...query, today };
}
