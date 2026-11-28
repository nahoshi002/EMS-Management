import { useQuery } from '@tanstack/react-query';
import { Button, Card, Space, Tabs, Tag, Typography } from 'antd';
import { useState } from 'react';
import { api, unwrap, type Schemas } from '@/api/client';
import { vi } from '@/i18n/vi';
import { formatDate } from '@/shared/dates';
import { useApiMutation } from '@/shared/useApiMutation';
import { DocumentDrawer } from './DocumentDrawer';
import { AssignmentTable, CloseAssignmentModal } from './DocumentWork';
import { ClientTable } from '@/shared/ClientTable';

const t = vi.document;
type Assignment = Schemas['AssignmentViewDto'];

/** Việc văn bản của tôi (chốt 2026-11-14): văn bản giao cho tôi / đơn vị của tôi (FR-DOC-003) và văn bản tôi cần đọc, xác nhận (FR-DOC-008). */
export function MyDocumentsPage() {
  const [viewingId, setViewingId] = useState<string | null>(null);
  const [closing, setClosing] = useState<{ a: Assignment; action: 'complete' | 'cancel' } | null>(null);
  const assignments = useQuery({ queryKey: ['document', 'myAssignments'], queryFn: () => unwrap(api.GET('/api/v1/Document_Assignment/Mine')) });
  const reads = useQuery({ queryKey: ['document', 'myReads'], queryFn: () => unwrap(api.GET('/api/v1/Document_Read_Requirement/Mine')) });
  const confirm = useApiMutation(
    (r: Schemas['MyReadDto']) => unwrap(api.POST('/api/v1/Document_Version/{id}/Read', { params: { path: { id: r.documentVersionId } } })),
    { invalidate: [['document'], ['dashboard']], success: t.confirmed },
  );
  const open = (assignments.data ?? []).filter((a) => a.assignment.status === 'Open').length;
  return (
    <Card title={t.my}>
      <Tabs items={[
        {
          key: 'assignments', label: <Space>{t.myAssignments}{open > 0 && <Tag color="blue">{open}</Tag>}</Space>,
          children: (
            <AssignmentTable rows={assignments.data ?? []} loading={assignments.isFetching} canCancel={false} showDocument onOpen={setViewingId}
              onAction={(a, action) => setClosing({ a, action })} listProps={{ toolbar: 'full', pageSize: 20, onReload: () => void assignments.refetch() }} />
          ),
        },
        {
          key: 'reads', label: <Space>{t.myReads}{(reads.data?.length ?? 0) > 0 && <Tag color="orange">{reads.data!.length}</Tag>}</Space>,
          children: (
            <ClientTable<Schemas['MyReadDto']> toolbar="full" onReload={() => void reads.refetch()}
              rowKey="requirementId" size="small" loading={reads.isFetching} dataSource={reads.data ?? []}
              locale={{ emptyText: t.nothing }} pageSize={20}
              columns={[
                { title: t.title, render: (_, r) => <Button type="link" size="small" onClick={() => setViewingId(r.documentId)}>{`${r.documentCode} – ${r.documentName}`}</Button> },
                { title: vi.document.versionNumber, dataIndex: 'versionNumber', width: 100 },
                { title: t.dueDate, width: 120, render: (_, r) => formatDate(r.dueDate) },
                {
                  title: '', width: 160,
                  render: (_, r) => <Button size="small" type="primary" loading={confirm.isPending} onClick={() => confirm.mutate(r)}>{t.confirmRead}</Button>,
                },
              ]} />
          ),
        },
      ]} />
      <Typography.Paragraph type="secondary" style={{ marginTop: 8 }}>{t.requireReadHint}</Typography.Paragraph>
      <CloseAssignmentModal target={closing} onClose={() => setClosing(null)} />
      <DocumentDrawer documentId={viewingId} onClose={() => setViewingId(null)} />
    </Card>
  );
}
