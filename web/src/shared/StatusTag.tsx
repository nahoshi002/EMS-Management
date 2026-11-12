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
  Operational: 'green',
  Faulty: 'red',
  Under_Maintenance: 'orange',
  Disposed: 'default',
  Pending_Acceptance: 'gold',
  Booked: 'blue',
  In_Use: 'cyan',
  Open: 'gold',
  In_Progress: 'cyan',
  Revoked: 'red',
  Verified: 'green',
  Needs_Info: 'orange',
  Accepted: 'green',
  Not_Accepted: 'red',
  Eligible: 'green',
  Not_Eligible: 'red',
  Undetermined: 'orange',
  Frozen: 'blue',
  Scheduled: 'cyan',
  Queued: 'default',
  Sending: 'cyan',
  Retry_Scheduled: 'orange',
  Accepted_By_Provider: 'blue',
  Delivered: 'green',
  Bounced: 'red',
  Failed: 'red',
  Unknown: 'volcano',
  Included: 'green',
  Removed: 'default',
  Invalid_Address: 'red',
  Duplicate: 'orange',
  Test: 'purple',
  Retired: 'default',
  Transient_Failure: 'orange',
  Permanent_Failure: 'red',
  Expired: 'default',
  Terminated: 'red',
  Assigned: 'blue',
  Done: 'green',
  Waived: 'purple',
  Withdrawn: 'default',
  Planned: 'blue',
  Closed: 'default',
};

export function StatusTag({ status }: { status: string | null | undefined }) {
  if (!status) return null;
  return <Tag color={COLORS[status] ?? 'default'}>{vi.status[status] ?? status}</Tag>;
}

/** Tùy chọn lọc trạng thái cho Select. */
export function statusOptions(values: readonly string[]) {
  return values.map((v) => ({ value: v, label: vi.status[v] ?? v }));
}
