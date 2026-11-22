import { useQuery } from '@tanstack/react-query';
import { api, unwrap } from '@/api/client';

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
  return (id: string) => {
    const s = workShifts.data?.items.find((w) => w.id === id);
    return s ? `${s.code} · ${s.startTime.slice(0, 5)}–${s.endTime.slice(0, 5)}` : '';
  };
}
