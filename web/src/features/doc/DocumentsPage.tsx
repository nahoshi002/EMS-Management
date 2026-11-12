import { useQuery } from '@tanstack/react-query';
import { Button, Card, Form, Input, Select, Space, Table } from 'antd';
import { useEffect, useState } from 'react';
import { api, ifMatch, unwrap, type Schemas } from '@/api/client';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { vi } from '@/i18n/vi';
import { formatDateTime } from '@/shared/dates';
import { EntityFormModal } from '@/shared/EntityFormModal';
import { ListToolbar, useOpenParam } from '@/shared/PageParts';
import { StatusTag, statusOptions } from '@/shared/StatusTag';
import { useListState } from '@/shared/useListState';
import { DocumentDrawer } from './DocumentDrawer';

type DocumentDto = Schemas['DocumentDto'];
type Values = Schemas['SaveDocumentRequest'];
type DocStatus = 'Draft' | 'Reviewed' | 'Signed' | 'Published' | 'Superseded' | 'Archived';

const STATUSES: DocStatus[] = ['Draft', 'Reviewed', 'Signed', 'Published', 'Superseded', 'Archived'];

/** FR-DOC-001..008: văn bản, phiên bản tệp bất biến, liên kết hồ sơ nguồn, vòng đời duyệt–ký–phát hành (AC08). */
export function DocumentsPage() {
  const { can } = useAuth();
  const list = useListState();
  const [status, setStatus] = useState<DocStatus>();
  const [editing, setEditing] = useState<DocumentDto | null | undefined>(undefined);
  const [viewingId, setViewingId] = useState<string | null>(null);
  const [openId, clearOpen] = useOpenParam();

  useEffect(() => {
    if (!openId) return;
    setViewingId(openId);
    clearOpen();
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [openId]);

  const q = useQuery({
    queryKey: ['document', 'list', list.query, status],
    queryFn: () => unwrap(api.GET('/api/v1/Document', { params: { query: { ...list.query, ...(status ? { Status: status } : {}) } } })),
  });

  return (
    <Card title={vi.document.title}>
      <ListToolbar
        onSearch={list.setSearch}
        onReload={() => void q.refetch()}
        onCreate={can(P.document.create) ? () => setEditing(null) : undefined}
        filters={
          <Select
            allowClear
            placeholder={vi.common.status}
            style={{ width: 180 }}
            options={statusOptions(STATUSES)}
            value={status}
            onChange={(v) => {
              setStatus(v);
              list.resetPage();
            }}
          />
        }
      />
      <Table<DocumentDto>
        rowKey="id"
        loading={q.isFetching}
        dataSource={q.data?.items ?? []}
        pagination={list.pagination(q.data)}
        columns={[
          { title: vi.common.code, dataIndex: 'code', width: 140 },
          { title: vi.common.name, dataIndex: 'name' },
          { title: vi.document.type, dataIndex: 'type', width: 150 },
          { title: vi.document.classification, dataIndex: 'classification', width: 130 },
          { title: vi.common.status, dataIndex: 'status', width: 140, render: (s: string) => <StatusTag status={s} /> },
          { title: vi.common.updatedAt, dataIndex: 'updatedAt', width: 150, render: (v: string | null, d) => formatDateTime(v ?? d.createdAt) },
          {
            title: vi.common.actions,
            width: 170,
            render: (_, d) => (
              <Space>
                <Button size="small" onClick={() => setViewingId(d.id)}>
                  {vi.common.detail}
                </Button>
                {d.status === 'Draft' && can(P.document.update) && (
                  <Button size="small" onClick={() => setEditing(d)}>
                    {vi.common.edit}
                  </Button>
                )}
              </Space>
            ),
          },
        ]}
      />
      <EntityFormModal<DocumentDto, Values>
        open={editing !== undefined}
        title={editing ? `${vi.common.edit} ${editing.code}` : `${vi.common.create} ${vi.document.title.toLowerCase()}`}
        entity={editing}
        toValues={(d) => ({ code: d.code, name: d.name, type: d.type, classification: d.classification })}
        create={async (v) => {
          const created = await unwrap(api.POST('/api/v1/Document', { body: v }));
          setViewingId(created.id);
        }}
        update={(d, v, rv) => unwrap(api.PATCH('/api/v1/Document/{id}', { params: { path: { id: d.id } }, body: v, headers: ifMatch(rv) }))}
        reload={(id) => unwrap(api.GET('/api/v1/Document/{id}', { params: { path: { id } } }))}
        compare={[
          { name: 'code', label: vi.common.code },
          { name: 'name', label: vi.common.name },
          { name: 'type', label: vi.document.type },
          { name: 'classification', label: vi.document.classification },
        ]}
        invalidate={[['document']]}
        onClose={() => setEditing(undefined)}
      >
        {() => (
          <>
            <Form.Item name="code" label={vi.common.code} rules={[{ required: true, message: vi.common.required }, { max: 50 }]}>
              <Input />
            </Form.Item>
            <Form.Item name="name" label={vi.common.name} rules={[{ required: true, message: vi.common.required }, { max: 255 }]}>
              <Input />
            </Form.Item>
            <Form.Item name="type" label={vi.document.type} rules={[{ required: true, message: vi.common.required }, { max: 100 }]}>
              <Input />
            </Form.Item>
            <Form.Item name="classification" label={vi.document.classification} rules={[{ required: true, message: vi.common.required }, { max: 100 }]}>
              <Input />
            </Form.Item>
          </>
        )}
      </EntityFormModal>
      <DocumentDrawer documentId={viewingId} onClose={() => setViewingId(null)} />
    </Card>
  );
}
