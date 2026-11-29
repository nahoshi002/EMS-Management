import { Alert, List, Space, Typography } from 'antd';
import { ApiError } from '@/api/problem';
import type { Schemas } from '@/api/client';
import { vi } from '@/i18n/vi';
import { formatDateTime } from '@/shared/dates';
import { StatusTag } from '@/shared/StatusTag';

export type EligibilityResult = Schemas['EligibilityResultDto'];

/** Lấy kết quả đánh giá từ 409 NotEligible (extension "eligibility" của ProblemDetails). */
export function eligibilityOf(error: unknown): EligibilityResult | null {
  if (error instanceof ApiError && error.problem.eligibility && typeof error.problem.eligibility === 'object') {
    return error.problem.eligibility as EligibilityResult;
  }
  return null;
}

/** Hiển thị kết quả Eligible / Not_Eligible / Undetermined kèm từng lý do (BR-EQC-06). */
export function EligibilityView({ result }: { result: EligibilityResult }) {
  return (
    <Space direction="vertical" style={{ width: '100%' }}>
      <Space wrap>
        <StatusTag status={result.result} />
        <Typography.Text type="secondary">
          {vi.ast.useRange}: {formatDateTime(result.useFrom)} → {formatDateTime(result.useTo)} · {vi.ast.evaluatedAt} {formatDateTime(result.evaluatedAt)}
        </Typography.Text>
      </Space>
      {result.reasons.length > 0 && (
        <List
          size="small"
          bordered
          dataSource={result.reasons}
          renderItem={(r) => (
            <List.Item>
              <Space direction="vertical" size={0}>
                <Typography.Text>{r.message}</Typography.Text>
                <Typography.Text type="secondary" style={{ fontSize: 12 }}>
                  {r.code}
                  {r.kind ? ` · ${vi.eqc.kinds[r.kind] ?? r.kind}` : ''}
                  {r.from || r.to ? ` · ${formatDateTime(r.from)} → ${formatDateTime(r.to)}` : ''}
                </Typography.Text>
              </Space>
            </List.Item>
          )}
        />
      )}
    </Space>
  );
}

/** Cảnh báo khi đặt lịch/bắt đầu dùng bị chặn vì chưa đủ điều kiện. */
export function NotEligibleAlert({ result }: { result: EligibilityResult }) {
  return (
    <Alert
      type="error"
      showIcon
      message={vi.ast.notEligibleTitle}
      description={
        <Space direction="vertical" style={{ width: '100%' }}>
          <span>{vi.ast.notEligibleHint}</span>
          <EligibilityView result={result} />
        </Space>
      }
    />
  );
}
