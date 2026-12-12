import { useQuery } from '@tanstack/react-query';
import { Button, Card, Checkbox, Select, Table, Tag } from 'antd';
import { useState } from 'react';
import { api, unwrap, type Schemas } from '@/api/client';
import { formatAmount } from '@/shared/format';
import { formatDate, formatDateTime } from '@/shared/dates';
import { ListToolbar } from '@/shared/PageParts';
import { StatusTag, statusOptions } from '@/shared/StatusTag';
import { useListState } from '@/shared/useListState';
import { useUrlFilters, ViewFilterTag } from '@/shared/urlFilters';
import { EquipmentDrawer } from './EquipmentDrawer';
import { tx } from '@/i18n';

type Row = Schemas['MaintenanceRequestListItemDto'];
type Status = 'Open' | 'In_Progress' | 'Completed' | 'Cancelled';
type Kind = 'Preventive' | 'Breakdown' | 'Recertification';

/**
 * FR-AST-004/005: phiếu bảo trì / báo hỏng trên mọi thiết bị xem được (GET /Maintenance_Request). Ô trang chủ "Yêu cầu bảo trì đang mở" mở
 * màn này với Open_Only=true (cùng điều kiện đếm). Bắt đầu / hoàn thành / hủy làm ở tab Bảo trì của thiết bị (nút "Thiết bị").
 */
export function MaintenancePage() {
  const list = useListState();
  const url = useUrlFilters();
  const [openOnly, setOpenOnly] = useState(() => url.flag('Open_Only'));
  const [overdue, setOverdue] = useState(() => url.flag('Overdue'));
  const [status, setStatus] = useState<Status>();
  const [kind, setKind] = useState<Kind>();
  const [viewingId, setViewingId] = useState<string | null>(null);

  const q = useQuery({
    queryKey: ['equipment', 'maintenanceList', list.query, openOnly, overdue, status, kind],
    queryFn: () =>
      unwrap(api.GET('/api/v1/Maintenance_Request', {
        params: {
          query: {
            ...list.query,
            ...(openOnly ? { Open_Only: true } : {}),
            ...(overdue ? { Overdue: true } : {}),
            ...(status ? { Status: status } : {}),
            ...(kind ? { Type: kind } : {}),
          },
        },
      })),
  });

  return (
    <Card title={tx.ast.maintenanceList}>
      <ViewFilterTag view={openOnly ? 'Open' : undefined} onClear={() => { setOpenOnly(false); url.clear('Open_Only'); list.resetPage(); }} />
      <ListToolbar list={list} fields={q.data?.fields}
        onSearch={list.setSearch}
        onReload={() => void q.refetch()}
        searchPlaceholder={tx.ast.searchEquipment}
        exportType="Maintenance_Request" exportParams={{ ...list.query, Open_Only: openOnly || undefined, Overdue: overdue || undefined, Status: status, Type: kind }}
        filters={
          <>
            <Select allowClear placeholder={tx.ast.maintenanceType} style={{ width: 190 }} value={kind}
              options={Object.entries(tx.ast.maintenanceTypes).map(([value, label]) => ({ value, label }))}
              onChange={(v) => { setKind(v); list.resetPage(); }} />
            <Select allowClear placeholder={tx.common.status} style={{ width: 170 }} value={status}
              options={statusOptions(['Open', 'In_Progress', 'Completed', 'Cancelled'])} onChange={(v) => { setStatus(v); list.resetPage(); }} />
            <Checkbox checked={overdue} onChange={(e) => { setOverdue(e.target.checked); list.resetPage(); }}>{tx.ast.overdueOnly}</Checkbox>
          </>
        }
      />
      <Table<Row>
        rowKey={(r) => r.request.id}
        loading={q.isFetching}
        dataSource={q.data?.items ?? []}
        pagination={list.pagination(q.data)}
        scroll={{ x: 1000 }}
        columns={list.columns([
          { title: tx.nav2.equipment, render: (_, r) => `${r.equipmentCode} – ${r.equipmentName}` },
          { title: tx.ast.maintenanceType, width: 170, render: (_, r) => tx.ast.maintenanceTypes[r.request.type] ?? r.request.type },
          {
            title: tx.shared.dueDate, width: 150,
            render: (_, r) => (
              <>
                {formatDate(r.request.dueDate)}
                {r.overdue && <Tag color="red" style={{ marginInlineStart: 6 }}>{tx.ast.overdue}</Tag>}
              </>
            ),
          },
          { title: tx.common.status, width: 140, render: (_, r) => <StatusTag status={r.request.status} /> },
          { title: tx.shared.result, render: (_, r) => r.request.result },
          { title: tx.shared.cost, width: 120, render: (_, r) => formatAmount(r.request.cost) },
          { title: tx.common.createdAt, width: 140, render: (_, r) => formatDateTime(r.request.createdAt) },
          {
            title: tx.common.actions, width: 110,
            render: (_, r) => <Button size="small" onClick={() => setViewingId(r.request.equipmentId)}>{tx.nav2.equipment}</Button>,
          },
        ], q.data)}
      />
      <EquipmentDrawer equipmentId={viewingId} onClose={() => { setViewingId(null); void q.refetch(); }} />
    </Card>
  );
}
