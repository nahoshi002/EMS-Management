import { DownloadOutlined } from '@ant-design/icons';
import { useQuery } from '@tanstack/react-query';
import { App, Button, Card, Form, Input, Select, Space, Table } from 'antd';
import { useEffect, useState } from 'react';
import { api, downloadFile, ifMatch, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { vi } from '@/i18n/vi';
import { EntityFormModal } from '@/shared/EntityFormModal';
import { filterOption, useDepartmentOptions, useEquipmentTypeOptions } from '@/shared/lookups';
import { ListToolbar, ReportFileButtons, useOpenParam } from '@/shared/PageParts';
import { StatusTag, statusOptions } from '@/shared/StatusTag';
import { useListState } from '@/shared/useListState';
import { EquipmentDrawer } from './EquipmentDrawer';
import { useUrlFilters, ViewFilterTag } from '@/shared/urlFilters';

type Equipment = Schemas['EquipmentDto'];
type Values = Schemas['SaveEquipmentRequest'];
type Lifecycle = 'Draft' | 'Active' | 'Disposed';
type Technical = 'Operational' | 'Faulty' | 'Under_Maintenance';

/** API-AST-01..06: hồ sơ thiết bị, bàn giao, đặt lịch, bảo trì, điều kiện sử dụng (CL07, SQ06). */
export function EquipmentPage() {
  const { can } = useAuth();
  const { message } = App.useApp();
  const list = useListState();
  const [typeId, setTypeId] = useState<string>();
  const [departmentId, setDepartmentId] = useState<string>();
  const [lifecycle, setLifecycle] = useState<Lifecycle>();
  const [technical, setTechnical] = useState<Technical>();
  const url = useUrlFilters();
  const [notOperational, setNotOperational] = useState(() => url.flag('Not_Operational'));
  const [editing, setEditing] = useState<Equipment | null | undefined>(undefined);
  const [viewingId, setViewingId] = useState<string | null>(null);
  const [openId, clearOpen] = useOpenParam();
  const types = useEquipmentTypeOptions();
  const departments = useDepartmentOptions();

  useEffect(() => {
    if (!openId) return;
    setViewingId(openId);
    clearOpen();
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [openId]);

  const q = useQuery({
    queryKey: ['equipment', 'list', list.query, typeId, departmentId, lifecycle, technical, notOperational],
    queryFn: () =>
      unwrap(
        api.GET('/api/v1/Equipment', {
          params: {
            query: {
              ...list.query,
              ...(typeId ? { Type_ID: typeId } : {}),
              ...(departmentId ? { Department_ID: departmentId } : {}),
              ...(lifecycle ? { Lifecycle_Status: lifecycle } : {}),
              ...(technical ? { Technical_Status: technical } : {}), ...(notOperational ? { Not_Operational: true } : {}),
            },
          },
        }),
      ),
  });

  const report = async (section: 'Statuses' | 'Due' | 'Costs') => {
    try {
      await downloadFile(`/api/v1/Equipment/Report?Format=csv&Section=${section}`, `equipment-${section}.csv`);
    } catch (e) {
      message.error(errorMessage(e));
    }
  };

  return (
    <Card
      title={vi.nav2.equipment}
      extra={
        can(P.equipment.report) && (
          <Space>
            {(['Statuses', 'Due', 'Costs'] as const).map((s) => (
              <Button key={s} size="small" icon={<DownloadOutlined />} onClick={() => void report(s)}>
                {vi.shared.downloadCsv} · {vi.shared.reportSections[s] ?? s}
              </Button>
            ))}
            <ReportFileButtons path="/api/v1/Equipment/Report" name="bao-cao-thiet-bi" />
          </Space>
        )
      }
    >
      <ViewFilterTag view={notOperational ? 'Not_Operational' : undefined} onClear={() => { setNotOperational(false); url.clear('Not_Operational'); list.resetPage(); }} />
<ListToolbar list={list} fields={q.data?.fields}
        onSearch={list.setSearch}
        onReload={() => void q.refetch()}
        exportType="Equipment" exportParams={{ ...list.query, Type_ID: typeId, Department_ID: departmentId, Lifecycle_Status: lifecycle, Technical_Status: technical, Not_Operational: notOperational || undefined }}
        onCreate={can(P.equipment.create) ? () => setEditing(null) : undefined}
        filters={
          <>
            <Select allowClear showSearch filterOption={filterOption} placeholder={vi.ast.type} style={{ width: 200 }} options={types.options} value={typeId}
              onChange={(v) => { setTypeId(v); list.resetPage(); }} />
            <Select allowClear showSearch filterOption={filterOption} placeholder={vi.employee.department} style={{ width: 200 }} options={departments.options}
              value={departmentId} onChange={(v) => { setDepartmentId(v); list.resetPage(); }} />
            <Select allowClear placeholder={vi.ast.lifecycleStatus} style={{ width: 160 }} options={statusOptions(['Draft', 'Active', 'Disposed'])} value={lifecycle}
              onChange={(v) => { setLifecycle(v); list.resetPage(); }} />
            <Select allowClear placeholder={vi.ast.technicalStatus} style={{ width: 170 }} options={statusOptions(['Operational', 'Faulty', 'Under_Maintenance'])}
              value={technical} onChange={(v) => { setTechnical(v); list.resetPage(); }} />
          </>
        }
      />
      <Table<Equipment>
        rowKey="id"
        loading={q.isFetching}
        dataSource={q.data?.items ?? []}
        pagination={list.pagination(q.data)}
        scroll={{ x: 1000 }}
        columns={list.columns([
          { title: vi.common.code, dataIndex: 'code', width: 130 },
          { title: vi.common.name, dataIndex: 'name' },
          { title: vi.ast.type, dataIndex: 'typeId', render: (id: string) => types.name(id) },
          { title: vi.ast.model, dataIndex: 'model', width: 130 },
          { title: vi.ast.serial, dataIndex: 'serialNumber', width: 140 },
          { title: vi.ast.technicalStatus, dataIndex: 'technicalStatus', width: 150, render: (s: string) => <StatusTag status={s} /> },
          { title: vi.ast.lifecycleStatus, dataIndex: 'lifecycleStatus', width: 130, render: (s: string) => <StatusTag status={s} /> },
          {
            title: vi.common.actions,
            width: 170,
            render: (_, e) => (
              <Space>
                <Button size="small" onClick={() => setViewingId(e.id)}>
                  {vi.common.detail}
                </Button>
                {can(P.equipment.update) && e.lifecycleStatus !== 'Disposed' && (
                  <Button size="small" onClick={() => setEditing(e)}>
                    {vi.common.edit}
                  </Button>
                )}
              </Space>
            ),
          },
        ], q.data)}
      />
      <EntityFormModal<Equipment, Values>
        open={editing !== undefined}
        title={editing ? `${vi.common.edit} ${editing.code}` : `${vi.common.create} ${vi.nav2.equipment.toLowerCase()}`}
        entity={editing}
        toValues={(e) => ({ typeId: e.typeId, code: e.code, name: e.name, model: e.model, serialNumber: e.serialNumber, itemId: e.itemId })}
        create={async (v) => {
          const created = await unwrap(api.POST('/api/v1/Equipment', { body: { ...v, itemId: v.itemId ?? null } }));
          setViewingId(created.id);
        }}
        update={(e, v, rv) =>
          unwrap(api.PATCH('/api/v1/Equipment/{id}', { params: { path: { id: e.id } }, body: { ...v, itemId: v.itemId ?? null }, headers: ifMatch(rv) }))
        }
        reload={(id) => unwrap(api.GET('/api/v1/Equipment/{id}', { params: { path: { id } } }))}
        compare={[
          { name: 'typeId', label: vi.ast.type, format: (v) => types.name(v as string) },
          { name: 'code', label: vi.common.code },
          { name: 'name', label: vi.common.name },
          { name: 'model', label: vi.ast.model },
          { name: 'serialNumber', label: vi.ast.serial },
        ]}
        invalidate={[['equipment']]}
        onClose={() => setEditing(undefined)}
      >
        {() => (
          <>
            <Form.Item name="typeId" label={vi.ast.type} rules={[{ required: true, message: vi.common.required }]}
              extra={editing && editing.lifecycleStatus !== 'Draft' ? vi.shared.equipmentCodeLocked : undefined}>
              <Select showSearch filterOption={filterOption} options={types.options} disabled={!!editing && editing.lifecycleStatus !== 'Draft'} />
            </Form.Item>
            <Form.Item name="code" label={vi.common.code} rules={[{ required: true, message: vi.common.required }, { max: 50 }]}>
              <Input disabled={!!editing && editing.lifecycleStatus !== 'Draft'} />
            </Form.Item>
            <Form.Item name="name" label={vi.common.name} rules={[{ required: true, message: vi.common.required }, { max: 255 }]}>
              <Input />
            </Form.Item>
            <Form.Item name="model" label={vi.ast.model} normalize={(v: string) => v || null}>
              <Input />
            </Form.Item>
            <Form.Item name="serialNumber" label={vi.ast.serial} normalize={(v: string) => v || null}>
              <Input />
            </Form.Item>
          </>
        )}
      </EntityFormModal>
      <EquipmentDrawer equipmentId={viewingId} onClose={() => setViewingId(null)} />
    </Card>
  );
}
