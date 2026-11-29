import { useQuery } from '@tanstack/react-query';
import { api, unwrap } from '@/api/client';

/**
 * Chế độ trình duyệt đang áp dụng cho một loại hồ sơ + chế độ trình ký văn bản (ADR-0010): đổi nút "Trình" → "Xác nhận" khi tắt duyệt,
 * ẩn bước ký khi tắt ký. Lỗi/đang tải → coi như bật duyệt (giữ nhãn cũ; máy chủ vẫn quyết định).
 */
export function useApprovalPolicy(resourceType: string) {
  const q = useQuery({
    queryKey: ['workflowPolicy', 'effective', resourceType],
    queryFn: () => unwrap(api.GET('/api/v1/Workflow_Policy/Effective', { params: { query: { Resource_Type: resourceType } } })),
    staleTime: 30_000,
  });
  return {
    approvalEnabled: q.data?.approvalEnabled ?? true,
    maxLevels: q.data?.maxLevels ?? null,
    globalOff: q.data?.globalOff ?? false,
    signingMode: (q.data?.documentSigningMode ?? 'Optional') as 'Optional' | 'Required' | 'Off',
  };
}
