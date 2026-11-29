import type { Tone } from '@/components/ui';

/** Màu trạng thái dùng chung (gộp 2026-11-29 – trước đây mỗi màn tự viết một hàm). */

/** Đơn có duyệt (nghỉ, đổi ca): duyệt → xanh; từ chối → đỏ; hủy / nháp → xám; còn lại đang chờ → vàng. */
export const approvalTone = (status: string): Tone =>
  status === 'Approved' ? 'success'
    : status === 'Rejected' || status === 'Declined' ? 'danger'
      : status === 'Cancelled' || status === 'Draft' ? 'default'
        : 'warning';

/** Mức cảnh báo ô trang chủ (Danger/Warning/Info). */
export const severityTone = (severity: string): Tone => (severity === 'Danger' ? 'danger' : severity === 'Warning' ? 'warning' : 'primary');

/** Lượt đặt thiết bị. */
export const bookingTone = (status: string): Tone => (status === 'In_Use' ? 'success' : status === 'Booked' ? 'primary' : 'default');

/** Tình trạng kỹ thuật thiết bị. */
export const technicalTone = (status: string): Tone => (status === 'Operational' ? 'success' : status === 'Under_Maintenance' ? 'warning' : 'danger');

/** Lượt chấm công GPS. */
export const punchTone = (status: string): Tone => (status === 'Accepted' ? 'success' : status === 'Rejected' ? 'danger' : 'warning');
