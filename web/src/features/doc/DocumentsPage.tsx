import { ReloadOutlined, PlusOutlined } from '@ant-design/icons';
import { useQuery } from '@tanstack/react-query';
import { Alert, Badge, Button, Card, Col, DatePicker, Input, Menu, Row, Select, Space, Table, Tabs, Typography } from 'antd';
import type { Dayjs } from 'dayjs';
import { useMemo, useState } from 'react';
import { api, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { formatDate, toDateOnly } from '@/shared/dates';
import { ExportButton, useOpenParamEffect } from '@/shared/PageParts';
import { StatusTag, statusOptions } from '@/shared/StatusTag';
import { useListState } from '@/shared/useListState';
import { DocumentDrawer } from './DocumentDrawer';
import { CreateDocumentModal } from './CreateDocumentModal';
import { DIRECTIONS, DirectionTag, URGENCIES, UrgencyTag, useDocumentTypes } from './RegistryParts';
import { useUrlFilters } from '@/shared/urlFilters';
import { AdvancedSearch } from '@/shared/columnFilters';
import { tx, language } from '@/i18n';

type Entry = Schemas['RegistryEntryDto'];
type DocStatus = 'Draft' | 'Reviewed' | 'Signed' | 'Published' | 'Superseded' | 'Archived';
const STATUSES: DocStatus[] = ['Draft', 'Reviewed', 'Signed', 'Published', 'Superseded', 'Archived'];
const t = tx.document;

/** Bộ lọc từ cây bên trái: tất cả, theo đơn vị, theo loại, chưa phân loại, đến hạn lưu. */
type Scope = { kind: 'all' } | { kind: 'department'; id: string } | { kind: 'type'; id: string } | { kind: 'unclassified' } | { kind: 'retention' }
  | { kind: 'unpublished' } | { kind: 'assignmentsOverdue' };
const URL_SCOPES = ['unclassified', 'retention', 'unpublished', 'assignmentsOverdue'];

/**
 * Sổ văn bản (chốt 2026-11-14): nhóm theo đơn vị quản lý hoặc loại (cây bên trái, có số lượng trong phạm vi quyền), tìm theo mã/số/tên/trích yếu/nơi gửi-nhận,
 * lọc hướng, độ khẩn, trạng thái, ngày văn bản; thêm văn bản kèm tệp một bước. FR-DOC-001/007.
 */
export function DocumentsPage() {
  const { can } = useAuth();
  const list = useListState();
  const url = useUrlFilters();
  // Thẻ trang chủ mở sổ văn bản theo phạm vi (?scope=retention|unpublished|assignmentsOverdue).
  const [scope, setScope] = useState<Scope>(() => (URL_SCOPES.includes(url.get('scope') ?? '') ? { kind: url.get('scope') } as Scope : { kind: 'all' }));
  const [direction, setDirection] = useState<string>();
  const [urgency, setUrgency] = useState<string>();
  const [status, setStatus] = useState<DocStatus>();
  const [range, setRange] = useState<[Dayjs | null, Dayjs | null] | null>(null);
  const [creating, setCreating] = useState(false);
  const [viewingId, setViewingId] = useState<string | null>(null);
  useOpenParamEffect((id) => setViewingId(id));

  const filters = {
    ...list.query,
    ...(scope.kind === 'department' ? { Department_ID: scope.id } : {}),
    ...(scope.kind === 'type' ? { Document_Type_ID: scope.id } : {}),
    ...(scope.kind === 'unclassified' ? { Unclassified: true } : {}),
    ...(scope.kind === 'retention' ? { Retention_Due: true } : {}),
    ...(scope.kind === 'unpublished' ? { Unpublished: true } : {}),
    ...(scope.kind === 'assignmentsOverdue' ? { Assignments_Overdue: true } : {}),
    ...(direction ? { Direction: direction as 'Incoming' } : {}),
    ...(urgency ? { Urgency: urgency as 'Normal' } : {}),
    ...(status ? { Status: status } : {}),
    ...(range?.[0] ? { From: toDateOnly(range[0])! } : {}),
    ...(range?.[1] ? { To: toDateOnly(range[1])! } : {}),
  };
  const q = useQuery({
    queryKey: ['document', 'registry', filters],
    queryFn: () => unwrap(api.GET('/api/v1/Document_Registry', { params: { query: filters } })),
  });
  const counts = useQuery({ queryKey: ['document', 'counts'], queryFn: () => unwrap(api.GET('/api/v1/Document_Registry/Counts')) });

  const choose = (s: Scope) => {
    setScope(s);
    list.resetPage();
  };
  const selectedKey = scope.kind === 'department' || scope.kind === 'type' ? `${scope.kind}:${scope.id}` : scope.kind;
  const countLabel = (name: string, n: number) => (
    <Space style={{ width: '100%', justifyContent: 'space-between' }}><Typography.Text ellipsis style={{ maxWidth: 170 }}>{name}</Typography.Text><Badge count={n} showZero color="#8c8c8c" overflowCount={999} /></Space>
  );
  const c = counts.data;
  // Mọi loại đang dùng (kể cả chưa có văn bản – số 0) + loại đã ngừng nhưng còn văn bản.
  const types = useDocumentTypes();
  const typeItems = useMemo(() => {
    const byId = new Map((c?.byType ?? []).map((x) => [x.id, x]));
    const active = (types.data ?? []).map((x) => ({ id: x.id, name: x.name, count: byId.get(x.id)?.count ?? 0 }));
    const rest = (c?.byType ?? []).filter((x) => !active.some((a) => a.id === x.id));
    return [...active, ...rest].sort((a, b) => a.name.localeCompare(b.name, language));
  }, [c, types.data]);
  const fixed = [
    { key: 'all', label: t.all },
    ...(c && c.unclassified > 0 ? [{ key: 'unclassified', label: countLabel(t.unclassified, c.unclassified) }] : []),
    ...(c && c.retentionDue > 0 ? [{ key: 'retention', label: countLabel(t.retentionDue, c.retentionDue) }] : []),
    ...(scope.kind === 'unpublished' ? [{ key: 'unpublished', label: tx.views.Unpublished }] : []),
    ...(scope.kind === 'assignmentsOverdue' ? [{ key: 'assignmentsOverdue', label: tx.views.Assignments_Overdue }] : []),
  ];
  const onMenu = ({ key }: { key: string }) => {
    if (key === 'all' || URL_SCOPES.includes(key)) return choose({ kind: key } as Scope);
    const [kind, id] = key.split(':');
    choose({ kind: kind as 'department' | 'type', id });
  };

  return (
    <Row gutter={16} wrap={false} style={{ alignItems: 'flex-start' }}>
      <Col flex="280px" style={{ minWidth: 0 }}>
        <Card size="small" title={t.registry} styles={{ body: { padding: 0 } }}>
          <Tabs size="small" centered items={[
            {
              key: 'department', label: t.byDepartment, children: (
                <Menu mode="inline" selectedKeys={[selectedKey]} onClick={onMenu} style={{ borderInlineEnd: 'none' }} aria-label={t.byDepartment}
                  items={[...fixed, ...(c?.byDepartment ?? []).map((x) => ({ key: `department:${x.id}`, label: countLabel(x.name, x.count) }))]} />
              ),
            },
            {
              key: 'type', label: t.byType, children: (
                <Menu mode="inline" selectedKeys={[selectedKey]} onClick={onMenu} style={{ borderInlineEnd: 'none' }} aria-label={t.byType}
                  items={[...fixed, ...typeItems.map((x) => ({ key: `type:${x.id}`, label: countLabel(x.name, x.count) }))]} />
              ),
            },
          ]} />
        </Card>
      </Col>
      <Col flex="auto" style={{ minWidth: 0 }}>
        <Card title={t.title} extra={can(P.document.create) && <Button type="primary" icon={<PlusOutlined />} onClick={() => setCreating(true)}>{t.create}</Button>}>
          <div className="ems-toolbar">
            <div className="ems-toolbar-filters">
              <Input.Search allowClear placeholder={tx.common.search} style={{ width: 260 }} onSearch={list.setSearch} onChange={(e) => !e.target.value && list.setSearch('')} />
              <AdvancedSearch fields={q.data?.fields} filters={list.filters} setFilters={list.setFilters} labels={list.labels} scope={window.location.pathname} />
              <Select allowClear placeholder={t.direction} style={{ width: 150 }} value={direction} onChange={(v) => { setDirection(v); list.resetPage(); }}
                options={DIRECTIONS.map((d) => ({ value: d, label: t.directions[d] }))} />
              <Select allowClear placeholder={t.urgency} style={{ width: 130 }} value={urgency} onChange={(v) => { setUrgency(v); list.resetPage(); }}
                options={URGENCIES.map((u) => ({ value: u, label: t.urgencies[u] }))} />
              <Select allowClear placeholder={tx.common.status} style={{ width: 160 }} value={status} onChange={(v) => { setStatus(v); list.resetPage(); }}
                options={statusOptions(STATUSES)} />
              <DatePicker.RangePicker format="DD/MM/YYYY" placeholder={[t.dateRange, '']} value={range} onChange={(v) => { setRange(v); list.resetPage(); }} />
            </div>
            <div className="ems-toolbar-actions">
              <Button icon={<ReloadOutlined />} onClick={() => { void q.refetch(); void counts.refetch(); }} aria-label={tx.common.reload} />
              <ExportButton type="Document_Registry" params={filters} />
            </div>
          </div>
          {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} style={{ marginBottom: 12 }} />}
          <Table<Entry>
            rowKey={(e) => e.document.id}
            size="small"
            loading={q.isFetching}
            dataSource={q.data?.items ?? []}
            pagination={list.pagination(q.data)}
            onRow={(e) => ({ onClick: () => setViewingId(e.document.id), style: { cursor: 'pointer' } })}
            columns={list.columns([
              { title: t.number, width: 150, render: (_, e) => <>{e.detail?.number ?? <Typography.Text type="secondary">{e.document.code}</Typography.Text>}</> },
              { title: t.documentDate, width: 110, render: (_, e) => formatDate(e.detail?.documentDate) },
              {
                title: `${t.name} / ${t.summary}`,
                render: (_, e) => (
                  <Space direction="vertical" size={0}>
                    <Space size={4} wrap><Typography.Text strong>{e.document.name}</Typography.Text><UrgencyTag value={e.detail?.urgency} /></Space>
                    {e.detail?.summary && <Typography.Text type="secondary" ellipsis style={{ maxWidth: 420 }}>{e.detail.summary}</Typography.Text>}
                    {e.openAssignments > 0 && <Typography.Text type="warning" style={{ fontSize: 12 }}>{t.openAssignments(e.openAssignments)}</Typography.Text>}
                  </Space>
                ),
              },
              { title: t.type, width: 140, render: (_, e) => e.typeName ?? <Typography.Text type="secondary">{t.unclassified}</Typography.Text> },
              { title: t.department, width: 180, render: (_, e) => e.departmentName },
              { title: t.direction, width: 110, render: (_, e) => <DirectionTag value={e.detail?.direction} /> },
              { title: tx.common.status, width: 130, render: (_, e) => <StatusTag status={e.document.status} /> },
            ], q.data)}
          />
        </Card>
      </Col>
      <CreateDocumentModal open={creating} onClose={() => setCreating(false)} onCreated={(id) => { setCreating(false); setViewingId(id); }} />
      <DocumentDrawer documentId={viewingId} onClose={() => setViewingId(null)} />
    </Row>
  );
}
