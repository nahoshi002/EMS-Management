import { Tag } from 'antd';
import { vi } from '@/i18n/vi';

const COLORS: Record<string, string> = {
  Active: 'green',
  Published: 'green',
  Approved: 'green',
  Completed: 'green',
  Draft: 'default',
  Inactive: 'default',
  Archived: 'default',
  Cancelled: 'default',
  Superseded: 'purple',
  Locked: 'red',
  Rejected: 'red',
  Pending: 'gold',
  Pending_Approval: 'gold',
  Submitted: 'gold',
  In_Review: 'gold',
  Waiting: 'default',
  Needs_Revision: 'orange',
  Returned: 'orange',
  Reviewed: 'blue',
  Signed: 'cyan',
};

export function StatusTag({ status }: { status: string | null | undefined }) {
  if (!status) return null;
  return <Tag color={COLORS[status] ?? 'default'}>{vi.status[status] ?? status}</Tag>;
}

/** Tùy chọn lọc trạng thái cho Select. */
export function statusOptions(values: readonly string[]) {
  return values.map((v) => ({ value: v, label: vi.status[v] ?? v }));
}
