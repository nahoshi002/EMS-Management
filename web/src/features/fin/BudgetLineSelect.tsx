import { useQuery, useQueryClient } from '@tanstack/react-query';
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
  const queryClient = useQueryClient();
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
    staleTime: 60_000,
  });

  // Đang có giá trị (sửa phiếu): tìm ngân sách chứa khoản mục đó để hiện đúng nhãn.
  // Sửa lỗi 2026-11-29: trước đây gọi tuần tự tới 200 API cho MỖI dòng đơn, không qua bộ nhớ đệm và không hủy khi đóng/đổi giá trị.
  // Nay: dùng chung bộ nhớ đệm ['budget','detail',id] (các dòng cùng phiếu dùng lại), mỗi lượt 8 yêu cầu song song, dừng khi tìm thấy hoặc khi hủy.
  useEffect(() => {
    if (!value || budgetId || !budgets.data) return;
    let cancelled = false;
    const items = budgets.data.items;
    const detailOf = (id: string) => queryClient.fetchQuery({
      queryKey: ['budget', 'detail', id],
      queryFn: () => unwrap(api.GET('/api/v1/Budget/{id}', { params: { path: { id } } })),
      staleTime: 60_000,
    }).catch(() => null);
    void (async () => {
      for (let i = 0; i < items.length && !cancelled; i += 8) {
        const chunk = items.slice(i, i + 8);
        const details = await Promise.all(chunk.map((b) => detailOf(b.id)));
        const hit = details.findIndex((d) => d?.lines.some((l) => l.id === value));
        if (hit >= 0) {
          if (!cancelled) setBudgetId(chunk[hit].id);
          return;
        }
      }
    })();
    return () => { cancelled = true; };
  }, [value, budgetId, budgets.data, queryClient]);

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
