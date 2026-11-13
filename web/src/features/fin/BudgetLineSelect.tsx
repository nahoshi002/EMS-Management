import { useQuery } from '@tanstack/react-query';
import { Input, Select, Space } from 'antd';
import { useEffect, useState } from 'react';
import { api, unwrap } from '@/api/client';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { vi } from '@/i18n/vi';
import { formatAmount } from '@/shared/format';
import { filterOption } from '@/shared/lookups';

interface Props {
  value?: string | null;
  onChange?: (value: string | null) => void;
  disabled?: boolean;
}

/**
 * Chọn khoản mục ngân sách: ngân sách đang dùng (Active) → khoản mục (kèm số khả dụng để người dùng tham khảo;
 * máy chủ vẫn kiểm tra vượt ngân sách). Không có quyền xem ngân sách thì nhập ID.
 */
export function BudgetLineSelect({ value, onChange, disabled }: Props) {
  const { can } = useAuth();
  const [budgetId, setBudgetId] = useState<string | null>(null);
  const budgets = useQuery({
    queryKey: ['budget', 'active'],
    queryFn: () => unwrap(api.GET('/api/v1/Budget', { params: { query: { Status: 'Active', Page_Size: 200 } } })),
    enabled: can(P.budget.read),
    staleTime: 60_000,
  });
  const detail = useQuery({
    queryKey: ['budget', 'detail', budgetId],
    queryFn: () => unwrap(api.GET('/api/v1/Budget/{id}', { params: { path: { id: budgetId! } } })),
    enabled: !!budgetId,
  });

  // Đang có giá trị (sửa phiếu): tìm ngân sách chứa khoản mục đó để hiện đúng nhãn.
  useEffect(() => {
    if (!value || budgetId || !budgets.data) return;
    void (async () => {
      for (const b of budgets.data.items) {
        const d = await unwrap(api.GET('/api/v1/Budget/{id}', { params: { path: { id: b.id } } }));
        if (d.lines.some((l) => l.id === value)) {
          setBudgetId(b.id);
          return;
        }
      }
    })();
  }, [value, budgetId, budgets.data]);

  if (!can(P.budget.read)) {
    return <Input value={value ?? ''} disabled={disabled} placeholder={vi.shared.uuidHint} onChange={(e) => onChange?.(e.target.value.trim() || null)} />;
  }
  const currency = detail.data?.budget.currencyCode ?? '';
  return (
    <Space.Compact style={{ width: '100%' }}>
      <Select
        showSearch
        filterOption={filterOption}
        placeholder={vi.fin.pickBudget}
        style={{ width: '45%' }}
        value={budgetId ?? undefined}
        disabled={disabled}
        loading={budgets.isFetching}
        options={(budgets.data?.items ?? []).map((b) => ({ value: b.id, label: `${b.code} v${b.versionNumber} (${b.currencyCode})` }))}
        onChange={(v: string) => {
          setBudgetId(v);
          onChange?.(null);
        }}
      />
      <Select
        showSearch
        filterOption={filterOption}
        placeholder={vi.fin.budgetLine}
        style={{ width: '55%' }}
        value={value ?? undefined}
        disabled={disabled || !budgetId}
        loading={detail.isFetching}
        options={(detail.data?.lines ?? []).map((l) => ({
          value: l.id,
          label: `${l.categoryCode} · ${vi.fin.available} ${formatAmount(l.availableAmount, currency)}`,
        }))}
        onChange={(v: string) => onChange?.(v)}
      />
    </Space.Compact>
  );
}
