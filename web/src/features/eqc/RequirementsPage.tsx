import { useQuery } from '@tanstack/react-query';
import { Alert, Button, Card, Checkbox, DatePicker, Form, Input, Radio, Select, Space, Table, Tag, type FormInstance } from 'antd';
import type { Dayjs } from 'dayjs';
import { useState } from 'react';
import { api, ifMatch, unwrap, type Schemas } from '@/api/client';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { vi } from '@/i18n/vi';
import { dayjs, formatDate, toDateOnly } from '@/shared/dates';
import { FormModal } from '@/shared/FormModal';
import { filterOption, useEquipmentOptions, useEquipmentTypeOptions } from '@/shared/lookups';
import { ListToolbar } from '@/shared/PageParts';

type Requirement = Schemas['EquipmentRequirementDto'];
type Kind = 'Inspection' | 'Calibration';

interface AddValues {
  target: 'type' | 'equipment';
  equipmentTypeId: string | null;
  equipmentId: string | null;
  kind: Kind;
  scope: string;
  isRequired: boolean;
  expiryRequired: boolean;
  effectiveFrom: Dayjs;
  effectiveTo: Dayjs | null;
  basis: string;
}

const required = [{ required: true, message: vi.common.required }];

/** FR-EQC-001, BR-EQC-01: yêu cầu giấy theo nhóm hoặc từng thiết bị, có phiên bản và ngày hiệu lực. */
export function RequirementsPage() {
  const { can } = useAuth();
  const canManage = can(P.requirement.manage);
  const types = useEquipmentTypeOptions();
  const equipment = useEquipmentOptions();
  const [typeId, setTypeId] = useState<string>();
  const [equipmentId, setEquipmentId] = useState<string>();
  const [kind, setKind] = useState<Kind>();
  const [adding, setAdding] = useState(false);
  const [ending, setEnding] = useState<Requirement | null>(null);

  const q = useQuery({
    queryKey: ['requirement', typeId, equipmentId, kind],
    queryFn: () =>
      unwrap(
        api.GET('/api/v1/Equipment_Requirement', {
          params: {
            query: {
              ...(typeId ? { Equipment_Type_ID: typeId } : {}),
              ...(equipmentId ? { Equipment_ID: equipmentId } : {}),
              ...(kind ? { Kind: kind } : {}),
            },
          },
        }),
      ),
  });


  return (
    <Card title={vi.eqc.requirementTitle}>
      <ListToolbar
        onReload={() => void q.refetch()}
        exportType="Equipment_Requirement" exportParams={{ Equipment_Type_ID: typeId, Equipment_ID: equipmentId, Kind: kind }}
        onCreate={canManage ? () => setAdding(true) : undefined}
        filters={
          <>
            <Select allowClear showSearch filterOption={filterOption} placeholder={vi.ast.type} style={{ width: 200 }} options={types.options} value={typeId} onChange={setTypeId} />
            <Select allowClear showSearch filterOption={filterOption} placeholder={vi.eqc.equipment} style={{ width: 220 }} options={equipment.options} value={equipmentId} onChange={setEquipmentId} />
            <Select allowClear placeholder={vi.eqc.kind} style={{ width: 140 }} value={kind}
              options={Object.entries(vi.eqc.kinds).map(([value, label]) => ({ value, label }))} onChange={(v) => setKind(v as Kind)} />
          </>
        }
      />
      <Table<Requirement>
        rowKey="id"
        loading={q.isFetching}
        dataSource={q.data ?? []}
        pagination={{ pageSize: 20, hideOnSinglePage: true }}
        scroll={{ x: 1000 }}
        columns={[
          {
            title: vi.eqc.appliesTo,
            render: (_, r) => (r.equipmentId ? `${vi.eqc.equipment}: ${equipment.name(r.equipmentId)}` : `${vi.ast.type}: ${types.name(r.equipmentTypeId)}`),
          },
          { title: vi.eqc.kind, dataIndex: 'kind', width: 110, render: (k: string) => vi.eqc.kinds[k] ?? k },
          { title: vi.eqc.version, dataIndex: 'versionNumber', width: 90 },
          { title: vi.eqc.scope, dataIndex: 'scope', ellipsis: true },
          {
            title: vi.eqc.isRequired,
            width: 170,
            render: (_, r) => (
              <Space size={4} wrap>
                {r.isRequired ? <Tag color="blue">{vi.eqc.isRequired}</Tag> : <Tag color="purple">{vi.labels.mien}</Tag>}
                {r.expiryRequired && <Tag>{vi.eqc.expiryRequired}</Tag>}
              </Space>
            ),
          },
          { title: vi.common.effectiveFrom, dataIndex: 'effectiveFrom', width: 110, render: formatDate },
          { title: vi.common.effectiveTo, dataIndex: 'effectiveTo', width: 110, render: formatDate },
          { title: vi.shared.basis, dataIndex: 'basis', ellipsis: true },
          {
            title: '',
            width: 140,
            render: (_, r) => canManage && !r.effectiveTo && <Button size="small" onClick={() => setEnding(r)}>{vi.eqc.endRequirement}</Button>,
          },
        ]}
      />

      <FormModal<AddValues>
        open={adding}
        width={640}
        title={vi.eqc.addRequirement}
        initialValues={{ target: 'type', kind: 'Inspection', isRequired: true, expiryRequired: true, effectiveFrom: dayjs() }}
        extra={<Alert type="info" showIcon message={vi.eqc.exemptHint} style={{ marginBottom: 12 }} />}
        onSubmit={(v) =>
          unwrap(api.POST('/api/v1/Equipment_Requirement', {
            body: {
              equipmentTypeId: v.target === 'type' ? v.equipmentTypeId : null,
              equipmentId: v.target === 'equipment' ? v.equipmentId : null,
              kind: v.kind,
              scope: v.scope,
              isRequired: v.isRequired,
              expiryRequired: v.expiryRequired,
              effectiveFrom: toDateOnly(v.effectiveFrom) ?? '',
              effectiveTo: toDateOnly(v.effectiveTo),
              basis: v.basis,
            },
          }))
        }
        invalidate={[['requirement']]}
        onClose={() => setAdding(false)}
      >
        {(form) => <AddFields form={form} typeOptions={types.options} equipmentOptions={equipment.options} />}
      </FormModal>

      <FormModal<{ effectiveTo: Dayjs }>
        open={ending !== null}
        title={vi.eqc.endRequirement}
        initialValues={{ effectiveTo: dayjs() }}
        onSubmit={(v) =>
          unwrap(api.POST('/api/v1/Equipment_Requirement/{id}/End', {
            params: { path: { id: ending!.id } }, body: { effectiveTo: toDateOnly(v.effectiveTo) ?? '' }, headers: ifMatch(ending!.rowVersion),
          }))
        }
        invalidate={[['requirement']]}
        onClose={() => setEnding(null)}
      >
        <Form.Item name="effectiveTo" label={vi.common.effectiveTo} rules={required}>
          <DatePicker format="DD/MM/YYYY" />
        </Form.Item>
      </FormModal>
    </Card>
  );
}

function AddFields({
  form,
  typeOptions,
  equipmentOptions,
}: {
  form: FormInstance;
  typeOptions: { value: string; label: string }[];
  equipmentOptions: { value: string; label: string }[];
}) {
  const target = Form.useWatch('target', form);
  return (
    <>
      <Form.Item name="target" label={vi.eqc.appliesTo}>
        <Radio.Group options={[{ value: 'type', label: vi.ast.type }, { value: 'equipment', label: vi.eqc.equipment }]} />
      </Form.Item>
      {target === 'equipment' ? (
        <Form.Item name="equipmentId" label={vi.eqc.equipment} rules={required}>
          <Select showSearch filterOption={filterOption} options={equipmentOptions} />
        </Form.Item>
      ) : (
        <Form.Item name="equipmentTypeId" label={vi.ast.type} rules={required}>
          <Select showSearch filterOption={filterOption} options={typeOptions} />
        </Form.Item>
      )}
      <Form.Item name="kind" label={vi.eqc.kind} rules={required}>
        <Select options={Object.entries(vi.eqc.kinds).map(([value, label]) => ({ value, label }))} />
      </Form.Item>
      <Form.Item name="scope" label={vi.eqc.scope} rules={[...required, { max: 500 }]}>
        <Input.TextArea rows={2} />
      </Form.Item>
      <Space>
        <Form.Item name="isRequired" valuePropName="checked"><Checkbox>{vi.eqc.isRequired}</Checkbox></Form.Item>
        <Form.Item name="expiryRequired" valuePropName="checked"><Checkbox>{vi.eqc.expiryRequired}</Checkbox></Form.Item>
      </Space>
      <Space>
        <Form.Item name="effectiveFrom" label={vi.common.effectiveFrom} rules={required}><DatePicker format="DD/MM/YYYY" /></Form.Item>
        <Form.Item name="effectiveTo" label={vi.common.effectiveTo}><DatePicker format="DD/MM/YYYY" /></Form.Item>
      </Space>
      <Form.Item name="basis" label={vi.shared.basis} rules={[...required]}>
        <Input.TextArea rows={2} />
      </Form.Item>
    </>
  );
}
