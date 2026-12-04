import { Checkbox, Col, DatePicker, Form, Input, Row, Select } from 'antd';
import type { Dayjs } from 'dayjs';
import { api, ifMatch, unwrap, type Schemas } from '@/api/client';
import { fromDateOnly, toDateOnly, toIsoOffset, dayjs } from '@/shared/dates';
import { EntityFormModal } from '@/shared/EntityFormModal';
import { filterOption, useEquipmentOptions } from '@/shared/lookups';
import { required } from '@/shared/forms';
import { tx } from '@/i18n';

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
      title={entity ? `${tx.common.edit} ${entity.number}` : defaults?.previousCertificateId ? tx.eqc.renew : `${tx.common.create} ${tx.eqc.title.toLowerCase()}`}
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
        { name: 'number', label: tx.shared.number },
        { name: 'issuer', label: tx.shared.issuer },
        { name: 'performedDate', label: tx.eqc.performedDate },
        { name: 'issuedDate', label: tx.eqc.issuedDate },
        { name: 'validFrom', label: tx.shared.validFrom },
        { name: 'validTo', label: tx.shared.validTo },
        { name: 'noExpiry', label: tx.shared.noExpiry },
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
      <Form.Item name="equipmentId" label={tx.eqc.equipment} rules={required} extra={lockEquipment ? tx.shared.certificateEquipmentLocked : undefined}>
        <Select showSearch filterOption={filterOption} options={equipmentOptions} disabled={lockEquipment} />
      </Form.Item>
      <Form.Item name="previousCertificateId" hidden>
        <Input />
      </Form.Item>
      <Row gutter={12}>
        <Col span={8}>
          <Form.Item name="kind" label={tx.eqc.kind} rules={required}>
            <Select options={Object.entries(tx.eqc.kinds).map(([value, label]) => ({ value, label }))} />
          </Form.Item>
        </Col>
        <Col span={8}>
          <Form.Item name="number" label={tx.shared.number} rules={[...required, { max: 100 }]}>
            <Input />
          </Form.Item>
        </Col>
        <Col span={8}>
          <Form.Item name="issuer" label={tx.shared.issuer} rules={[...required, { max: 255 }]}>
            <Input />
          </Form.Item>
        </Col>
      </Row>
      <Row gutter={12}>
        <Col span={12}>
          <Form.Item name="performedDate" label={tx.eqc.performedDate} rules={required}>
            <DatePicker format="DD/MM/YYYY" style={{ width: '100%' }} />
          </Form.Item>
        </Col>
        <Col span={12}>
          <Form.Item name="issuedDate" label={tx.eqc.issuedDate} rules={required}>
            <DatePicker format="DD/MM/YYYY" style={{ width: '100%' }} />
          </Form.Item>
        </Col>
      </Row>
      <Row gutter={12}>
        <Col span={12}>
          <Form.Item name="timeBasis" label={tx.eqc.timeBasis} rules={required}>
            <Select options={Object.entries(tx.eqc.timeBases).map(([value, label]) => ({ value, label }))} />
          </Form.Item>
        </Col>
        <Col span={12}>
          <Form.Item name="noExpiry" valuePropName="checked" label=" ">
            <Checkbox>{tx.shared.noExpiry}</Checkbox>
          </Form.Item>
        </Col>
      </Row>
      {exact ? (
        <Row gutter={12}>
          <Col span={12}>
            <Form.Item name="validFromAt" label={tx.eqc.validFromAt} rules={required}>
              <DatePicker showTime={{ format: 'HH:mm' }} format="DD/MM/YYYY HH:mm" style={{ width: '100%' }} />
            </Form.Item>
          </Col>
          <Col span={12}>
            <Form.Item name="validUntilAt" label={tx.eqc.validUntilAt} rules={noExpiry ? [] : required}>
              <DatePicker showTime={{ format: 'HH:mm' }} format="DD/MM/YYYY HH:mm" style={{ width: '100%' }} disabled={!!noExpiry} />
            </Form.Item>
          </Col>
        </Row>
      ) : (
        <Row gutter={12}>
          <Col span={12}>
            <Form.Item name="validFrom" label={tx.shared.validFrom} rules={required}>
              <DatePicker format="DD/MM/YYYY" style={{ width: '100%' }} />
            </Form.Item>
          </Col>
          <Col span={12}>
            <Form.Item name="validTo" label={tx.shared.validTo} rules={noExpiry ? [] : required}>
              <DatePicker format="DD/MM/YYYY" style={{ width: '100%' }} disabled={!!noExpiry} />
            </Form.Item>
          </Col>
        </Row>
      )}
    </>
  );
}
