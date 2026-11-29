import { useQuery } from '@tanstack/react-query';
import { Alert, Card, Select, Tag, Typography } from 'antd';
import { Link } from 'react-router-dom';
import { api, ifMatch, unwrap } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { vi } from '@/i18n/vi';
import { useApiMutation } from '@/shared/useApiMutation';
import { ClientTable } from '@/shared/ClientTable';

const t = vi.approvalMode;

/** Giá trị ô chọn: Workflow | Workflow:1..3 | Off. */
function toChoice(mode?: string | null, maxLevels?: number | null) {
  if (mode === 'Off') return 'Off';
  return maxLevels ? `Workflow:${maxLevels}` : 'Workflow';
}

/**
 * Chế độ duyệt theo loại hồ sơ (chốt 2026-11-28, ADR-0010): theo quy trình / tối đa 1–3 cấp / tắt duyệt. Công tắc chung ở Cấu hình hệ thống.
 * Đổi chế độ chỉ áp dụng cho hồ sơ trình SAU đó; quy trình đang chạy giữ nguyên.
 */
export function ApprovalModes({ resourceTypes }: { resourceTypes: { value: string; label: string }[] }) {
  const { can } = useAuth();
  const manage = can(P.workflowDefinition.manage);
  const q = useQuery({ queryKey: ['workflowPolicy', 'list'], queryFn: () => unwrap(api.GET('/api/v1/Workflow_Policy')) });
  const save = useApiMutation(
    ({ resourceType, choice }: { resourceType: string; choice: string }) => {
      const [mode, levels] = choice.split(':');
      const current = q.data?.policies.find((p) => p.resourceType === resourceType);
      return unwrap(api.PUT('/api/v1/Workflow_Policy', {
        body: { resourceType, mode, maxLevels: levels ? Number(levels) : null },
        headers: current?.rowVersion ? ifMatch(current.rowVersion) : undefined,
      }));
    },
    { invalidate: [['workflowPolicy']], success: t.saved },
  );
  const rows = resourceTypes.map((r) => {
    const p = q.data?.policies.find((x) => x.resourceType === r.value);
    return { ...r, choice: toChoice(p?.mode, p?.maxLevels) };
  });
  return (
    <Card title={t.title} id="approval-modes">
      <Typography.Paragraph type="secondary">{t.hint}</Typography.Paragraph>
      {q.data?.globalOff && (
        <Alert type="warning" showIcon style={{ marginBottom: 12 }} message={t.globalOff}
          description={<Link to="/sys/settings">{t.openSettings}</Link>} />
      )}
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
      <ClientTable
        rowKey="value"
        pageSize={50}

        size="small"
        loading={q.isFetching}
        dataSource={rows}
        columns={[
          { title: vi.sys.resourceType, dataIndex: 'label', render: (l: string, r) => <>{l} <Typography.Text type="secondary">({r.value})</Typography.Text></> },
          {
            title: t.mode,
            width: 280,
            render: (_, r) => manage ? (
              <Select style={{ width: 240 }} value={r.choice} aria-label={`${t.mode} ${r.label}`} disabled={save.isPending}
                onChange={(choice) => save.mutate({ resourceType: r.value, choice })}
                options={Object.entries(t.choices).map(([value, label]) => ({ value, label }))} />
            ) : <Tag color={r.choice === 'Off' ? 'orange' : 'blue'}>{t.choices[r.choice]}</Tag>,
          },
        ]}
      />
    </Card>
  );
}
