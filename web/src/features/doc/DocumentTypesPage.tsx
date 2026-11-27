import { PlusOutlined } from '@ant-design/icons';
import { Button, Card, Form, Input, InputNumber, Space, Switch, Table } from 'antd';
import { useState } from 'react';
import { api, ifMatch, unwrap, type Schemas } from '@/api/client';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { vi } from '@/i18n/vi';
import { FormModal } from '@/shared/FormModal';
import { ExportButton } from '@/shared/PageParts';
import { StatusTag } from '@/shared/StatusTag';
import { useApiMutation } from '@/shared/useApiMutation';
import { useDocumentTypes } from './RegistryParts';

type DocType = Schemas['DocumentTypeDto'];
const t = vi.document;
const required = [{ required: true, message: vi.common.required }];

/** Danh mục loại văn bản (chốt 2026-11-14): mã, tên, ký hiệu trong số văn bản, thời hạn lưu mặc định; ngừng thay xóa. */
export function DocumentTypesPage() {
  const { can } = useAuth();
  const manage = can(P.document.typeManage);
  const [editing, setEditing] = useState<DocType | 'new' | null>(null);
  const q = useDocumentTypes(true);
  const toggle = useApiMutation(
    (x: DocType) => x.status === 'Active'
      ? unwrap(api.POST('/api/v1/Document_Type/{id}/Deactivate', { params: { path: { id: x.id } }, headers: ifMatch(x.rowVersion) }))
      : unwrap(api.POST('/api/v1/Document_Type/{id}/Activate', { params: { path: { id: x.id } }, headers: ifMatch(x.rowVersion) })),
    { invalidate: [['documentType']] },
  );
  const current = editing === 'new' ? null : editing;
  return (
    <Card title={t.types} extra={(
      <Space>
        <ExportButton type="Document_Type" params={{ Include_Inactive: true }} />
        {manage && <Button type="primary" icon={<PlusOutlined />} onClick={() => setEditing('new')}>{t.addType}</Button>}
      </Space>
    )}>
      <Table<DocType> rowKey="id" size="small" loading={q.isFetching} dataSource={q.data ?? []} pagination={false}
        columns={[
          { title: t.typeCode, dataIndex: 'code', width: 120 },
          { title: t.symbol, dataIndex: 'symbol', width: 100 },
          { title: t.typeName, dataIndex: 'name' },
          { title: t.retentionYears, dataIndex: 'retentionYears', width: 160, render: (v: number | null) => v ?? t.forever },
          { title: vi.common.status, dataIndex: 'status', width: 150, render: (v: string) => <StatusTag status={v} /> },
          {
            title: '', width: 180,
            render: (_, x) => manage && (
              <Space>
                <Button size="small" onClick={() => setEditing(x)}>{vi.common.edit}</Button>
                <Switch size="small" checked={x.status === 'Active'} onChange={() => toggle.mutate(x)} aria-label={`${vi.common.status} ${x.code}`} />
              </Space>
            ),
          },
        ]} />
      <FormModal<Schemas['SaveDocumentTypeRequest']> open={editing !== null} title={current ? t.editType : t.addType}
        initialValues={current ? { code: current.code, name: current.name, symbol: current.symbol, retentionYears: current.retentionYears } : {}}
        versioned={current ? {
          rowVersion: current.rowVersion,
          reload: async () => {
            const x = (await unwrap(api.GET('/api/v1/Document_Type', { params: { query: { Include_Inactive: true } } }))).find((y) => y.id === current.id);
            if (!x) throw new Error(vi.common.notFound);
            return { values: { code: x.code, name: x.name, symbol: x.symbol, retentionYears: x.retentionYears }, rowVersion: x.rowVersion };
          },
          compare: [
            { name: 'name', label: t.typeName },
            { name: 'symbol', label: t.symbol },
            { name: 'retentionYears', label: t.retentionYears },
          ],
        } : undefined}
        onSubmit={(v, rv) => current
          ? unwrap(api.PATCH('/api/v1/Document_Type/{id}', { params: { path: { id: current.id } }, body: { ...v, code: current.code, retentionYears: v.retentionYears ?? null }, headers: ifMatch(rv ?? current.rowVersion) }))
          : unwrap(api.POST('/api/v1/Document_Type', { body: { ...v, retentionYears: v.retentionYears ?? null } }))}
        invalidate={[['documentType']]} onClose={() => setEditing(null)}>
        <Form.Item name="code" label={t.typeCode} rules={required}><Input maxLength={30} disabled={!!current} /></Form.Item>
        <Form.Item name="name" label={t.typeName} rules={required}><Input maxLength={200} /></Form.Item>
        <Form.Item name="symbol" label={t.symbol} rules={required} extra={t.symbolHint}><Input maxLength={20} style={{ width: 160 }} /></Form.Item>
        <Form.Item name="retentionYears" label={t.retentionYears} extra={t.retentionHint}><InputNumber min={1} max={100} /></Form.Item>
      </FormModal>
    </Card>
  );
}
