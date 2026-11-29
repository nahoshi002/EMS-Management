import { vi } from '@/i18n/vi';
import { useApprovalPolicy } from './approvalPolicy';
import { ConfirmButton } from './PageParts';

/**
 * Nhãn nút trình theo chế độ trình duyệt của loại hồ sơ (ADR-0010): bật duyệt → "Trình duyệt"; tắt duyệt → "Xác nhận" (hồ sơ được duyệt
 * ngay). Dùng cho nút thường hoặc nút OK của hộp thoại trình.
 */
export function useSubmitLabel(resourceType: string) {
  const policy = useApprovalPolicy(resourceType);
  return {
    approvalEnabled: policy.approvalEnabled,
    label: policy.approvalEnabled ? vi.common.submit : vi.approvalMode.confirm,
    /** Câu hỏi xác nhận; <paramref name="hint"/> = lưu ý riêng của màn (vd giữ ngân sách). */
    title: (hint?: string) => [policy.approvalEnabled ? vi.common.submitConfirm : vi.approvalMode.confirmHint, hint].filter(Boolean).join(' '),
  };
}

/** Nút "Trình duyệt" / "Xác nhận" có hỏi lại, dùng chung cho mọi loại hồ sơ đi qua quy trình duyệt. */
export function SubmitButton({ resourceType, onConfirm, loading, hint }: {
  resourceType: string;
  onConfirm: () => void;
  loading?: boolean;
  hint?: string;
}) {
  const s = useSubmitLabel(resourceType);
  return <ConfirmButton title={s.title(hint)} onConfirm={onConfirm} loading={loading}>{s.label}</ConfirmButton>;
}
