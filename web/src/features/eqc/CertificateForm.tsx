import { Checkbox, Col, DatePicker, Form, Input, Row, Select } from 'antd';
import type { Dayjs } from 'dayjs';
import { api, ifMatch, unwrap, type Schemas } from '@/api/client';
import { vi } from '@/i18n/vi';
import { fromDateOnly, toDateOnly, toIsoOffset, dayjs } from '@/shared/dates';
import { EntityFormModal } from '@/shared/EntityFormModal';
import { filterOption, useEquipmentOptions } from '@/shared/lookups';

export type Certificate = Schemas['EquipmentCertificateDto'];

export interface CertificateValues {
  equipmentId: string;
  previousCertificateId: string | null;
  kind: 'Inspection' | 'Calibration';
  number: string;
  issuer: string;
  performedDate: Dayjs | null;
  issuedDate: Dayjs | null;
  timeBasis: 'Date_Only' | 'Exact_Time';
  validFrom: Dayjs | null;
  validTo: Dayjs | null;
  validFromAt: Dayjs | null;
  validUntilAt: Dayjs | null;
  noExpiry: boolean;
}

const required = [{ required: true, message: vi.common.required }];

const toRequest = (v: CertificateValues): Schemas['SaveEquipmentCertificateRequest'] => {
  const exact = v.timeBasis === 'Exact_Time';
  return {
    equipmentId: v.equipmentId,
    previousCertificateId: v.previousCertificateId ?? null,
    kind: v.kind,
    number: v.number,
    issuer: v.issuer,
    performedDate: toDateOnly(v.performedDate) ?? '',
    issuedDate: toDateOnly(v.issuedDate) ?? '',
    timeBasis: v.timeBasis,
    validFrom: exact ? null : toDateOnly(v.validFrom),
    validTo: exact || v.noExpiry ? null : toDateOnly(v.validTo),
    validFromAt: exact ? toIsoOffset(v.validFromAt) : null,
    validUntilAt: exact && !v.noExpiry ? toIsoOffset(v.validUntilAt) : null,
    noExpiry: v.noExpiry,
  };
};

export const certificateToValues = (c: Certificate): CertificateValues => ({
  equipmentId: c.equipmentId,
  previousCertificateId: c.previousCertificateId,
  kind: c.kind as CertificateValues['kind'],
  number: c.number,
  issuer: c.issuer,
  performedDate: fromDateOnly(c.performedDate),
  issuedDate: fromDateOnly(c.issuedDate),
  timeBasis: c.timeBasis as CertificateValues['timeBasis'],
  validFrom: fromDateOnly(c.validFrom),
  validTo: fromDateOnly(c.validTo),
  validFromAt: c.validFromAt ? dayjs(c.validFromAt) : null,
  validUntilAt: c.validUntilAt ? dayjs(c.validUntilAt) : null,
  noExpiry: c.noExpiry,
});

const reloadCertificate = async (id: string) =>
  (await unwrap(api.GET('/api/v1/Equipment_Certificate/{id}', { params: { path: { id } } }))).certificate;

/**
 * API-EQC-02/04: lập/sửa giấy nháp. Gia hạn = hồ sơ kỳ mới liên kết kỳ trước (FR-EQC-007) – truyền defaults.previousCertificateId.
 * Hiệu lực theo ngày (Date_Only) hoặc theo thời điểm chính xác (Exact_Time) – quy ước khoảng [đầu, cuối) D16.
 */
export function CertificateFormModal({
  open,
  entity,
  defaults,
  onClose,
  onCreated,
}: {
  open: boolean;
  entity?: Certificate | null;
  defaults?: Partial<CertificateValues>;
  onClose: () => void;
  onCreated?: () => void;
}) {
  const equipment = useEquipmentOptions();
  return (
    <EntityFormModal<Certificate, CertificateValues>
      open={open}
      width={720}
      title={entity ? `${vi.common.edit} ${entity.number}` : defaults?.previousCertificateId ? vi.eqc.renew : `${vi.common.create} ${vi.eqc.title.toLowerCase()}`}
      entity={entity}
      defaults={{ kind: 'Inspection', timeBasis: 'Date_Only', noExpiry: false, ...defaults }}
      toValues={certificateToValues}
      create={async (v) => {
        await unwrap(api.POST('/api/v1/Equipment_Certificate', { body: toRequest(v) }));
        onCreated?.();
      }}
      update={(c, v, rv) =>
        unwrap(api.PATCH('/api/v1/Equipment_Certificate/{id}', { params: { path: { id: c.id } }, body: toRequest(v), headers: ifMatch(rv) }))
      }
      reload={reloadCertificate}
      compare={[
        { name: 'number', label: vi.shared.number },
        { name: 'issuer', label: vi.shared.issuer },
        { name: 'performedDate', label: vi.eqc.performedDate },
        { name: 'issuedDate', label: vi.eqc.issuedDate },
        { name: 'validFrom', label: vi.shared.validFrom },
        { name: 'validTo', label: vi.shared.validTo },
        { name: 'noExpiry', label: vi.shared.noExpiry },
      ]}
      invalidate={[['certificate']]}
      onClose={onClose}
    >
      {() => <CertificateFields equipmentOptions={equipment.options} lockEquipment={!!entity || !!defaults?.equipmentId} />}
    </EntityFormModal>
  );
}

function CertificateFields({ equipmentOptions, lockEquipment }: { equipmentOptions: { value: string; label: string }[]; lockEquipment: boolean }) {
  const form = Form.useFormInstance<CertificateValues>();
  const timeBasis = Form.useWatch('timeBasis', form);
  const noExpiry = Form.useWatch('noExpiry', form);
  const exact = timeBasis === 'Exact_Time';
  return (
    <>
      <Form.Item name="equipmentId" label={vi.eqc.equipment} rules={required} extra={lockEquipment ? 'Thiết bị không đổi sau khi lập (API-EQC-04).' : undefined}>
        <Select showSearch filterOption={filterOption} options={equipmentOptions} disabled={lockEquipment} />
      </Form.Item>
      <Form.Item name="previousCertificateId" hidden>
        <Input />
      </Form.Item>
      <Row gutter={12}>
        <Col span={8}>
          <Form.Item name="kind" label={vi.eqc.kind} rules={required}>
            <Select options={Object.entries(vi.eqc.kinds).map(([value, label]) => ({ value, label }))} />
          </Form.Item>
        </Col>
        <Col span={8}>
          <Form.Item name="number" label={vi.shared.number} rules={[...required, { max: 100 }]}>
            <Input />
          </Form.Item>
        </Col>
        <Col span={8}>
          <Form.Item name="issuer" label={vi.shared.issuer} rules={[...required, { max: 255 }]}>
            <Input />
          </Form.Item>
        </Col>
      </Row>
      <Row gutter={12}>
        <Col span={12}>
          <Form.Item name="performedDate" label={vi.eqc.performedDate} rules={required}>
            <DatePicker format="DD/MM/YYYY" style={{ width: '100%' }} />
          </Form.Item>
        </Col>
        <Col span={12}>
          <Form.Item name="issuedDate" label={vi.eqc.issuedDate} rules={required}>
            <DatePicker format="DD/MM/YYYY" style={{ width: '100%' }} />
          </Form.Item>
        </Col>
      </Row>
      <Row gutter={12}>
        <Col span={12}>
          <Form.Item name="timeBasis" label={vi.eqc.timeBasis} rules={required}>
            <Select options={Object.entries(vi.eqc.timeBases).map(([value, label]) => ({ value, label }))} />
          </Form.Item>
        </Col>
        <Col span={12}>
          <Form.Item name="noExpiry" valuePropName="checked" label=" ">
            <Checkbox>{vi.shared.noExpiry}</Checkbox>
          </Form.Item>
        </Col>
      </Row>
      {exact ? (
        <Row gutter={12}>
          <Col span={12}>
            <Form.Item name="validFromAt" label={vi.eqc.validFromAt} rules={required}>
              <DatePicker showTime={{ format: 'HH:mm' }} format="DD/MM/YYYY HH:mm" style={{ width: '100%' }} />
            </Form.Item>
          </Col>
          <Col span={12}>
            <Form.Item name="validUntilAt" label={vi.eqc.validUntilAt} rules={noExpiry ? [] : required}>
              <DatePicker showTime={{ format: 'HH:mm' }} format="DD/MM/YYYY HH:mm" style={{ width: '100%' }} disabled={!!noExpiry} />
            </Form.Item>
          </Col>
        </Row>
      ) : (
        <Row gutter={12}>
          <Col span={12}>
            <Form.Item name="validFrom" label={vi.shared.validFrom} rules={required}>
              <DatePicker format="DD/MM/YYYY" style={{ width: '100%' }} />
            </Form.Item>
          </Col>
          <Col span={12}>
            <Form.Item name="validTo" label={vi.shared.validTo} rules={noExpiry ? [] : required}>
              <DatePicker format="DD/MM/YYYY" style={{ width: '100%' }} disabled={!!noExpiry} />
            </Form.Item>
          </Col>
        </Row>
      )}
    </>
  );
}
