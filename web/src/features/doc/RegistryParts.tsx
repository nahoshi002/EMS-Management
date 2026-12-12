import { useQuery } from '@tanstack/react-query';
import { DatePicker, Form, Input, Radio, Select, Space, Tag } from 'antd';
import type { Dayjs } from 'dayjs';
import { api, unwrap, type Schemas } from '@/api/client';
import { fromDateOnly, toDateOnly } from '@/shared/dates';
import { DepartmentSelect, DocumentSelect } from '@/shared/pickers';
import { required } from '@/shared/forms';
import { tx } from '@/i18n';

const t = tx.document;
export const DIRECTIONS = ['Outgoing', 'Incoming', 'Internal'] as const;
export const URGENCIES = ['Normal', 'Urgent', 'Flash'] as const;

/** Giá trị biểu mẫu thông tin đến/đi (ngày dạng Dayjs). */
export interface DetailValues {
  departmentId: string;
  documentTypeId: string;
  direction: string;
  number?: string;
  documentDate?: Dayjs | null;
  receivedDate?: Dayjs | null;
  urgency: string;
  counterparty?: string;
  summary?: string;
  /** LN-C15: văn bản đã phát hành bị văn bản này thay thế. */
  replacesDocumentId?: string | null;
}

export function toDetailRequest(v: DetailValues): Schemas['SaveDocumentDetailRequest'] {
  return {
    departmentId: v.departmentId, documentTypeId: v.documentTypeId, direction: v.direction, number: v.number?.trim() || null,
    documentDate: toDateOnly(v.documentDate), receivedDate: toDateOnly(v.receivedDate), urgency: v.urgency,
    counterparty: v.counterparty?.trim() || null, summary: v.summary?.trim() || null, replacesDocumentId: v.replacesDocumentId || null,
  };
}

export function fromDetail(d: Schemas['DocumentDetailDto'] | null | undefined, fallbackDepartment?: string | null): Partial<DetailValues> {
  if (!d) return { direction: 'Outgoing', urgency: 'Normal', departmentId: fallbackDepartment ?? undefined };
  return {
    departmentId: d.departmentId, documentTypeId: d.documentTypeId, direction: d.direction, number: d.number ?? undefined,
    documentDate: fromDateOnly(d.documentDate), receivedDate: fromDateOnly(d.receivedDate), urgency: d.urgency,
    counterparty: d.counterparty ?? undefined, summary: d.summary ?? undefined, replacesDocumentId: d.replacesDocumentId ?? null,
  };
}

export function useDocumentTypes(includeInactive = false) {
  return useQuery({
    queryKey: ['documentType', includeInactive],
    queryFn: () => unwrap(api.GET('/api/v1/Document_Type', { params: { query: { Include_Inactive: includeInactive } } })),
    staleTime: 60_000,
  });
}

export function UrgencyTag({ value }: { value?: string | null }) {
  if (!value || value === 'Normal') return null;
  return <Tag color={value === 'Flash' ? 'red' : 'orange'}>{t.urgencies[value] ?? value}</Tag>;
}

export function DirectionTag({ value }: { value?: string | null }) {
  if (!value) return null;
  return <Tag color={value === 'Incoming' ? 'blue' : value === 'Outgoing' ? 'green' : 'default'}>{t.directions[value] ?? value}</Tag>;
}

/** Trường thông tin văn bản đến/đi dùng chung cho tạo mới và sửa. <paramref name="locked"/>: sau khi duyệt – khóa loại và đơn vị. */
export function DetailFields({ locked = false }: { locked?: boolean }) {
  const types = useDocumentTypes();
  const direction = Form.useWatch<string | undefined>('direction');
  const incoming = direction === 'Incoming';
  const number = Form.useWatch<string | undefined>('number');
  const typeId = Form.useWatch<string | undefined>('documentTypeId');
  // TN-12: loại đánh số tự động / không đánh số → không nhập số (trừ văn bản đến giữ số gốc).
  const numberMode = (types.data ?? []).find((x) => x.id === typeId)?.numberMode ?? 'Manual';
  const typed = incoming || numberMode === 'Manual';
  return (
    <>
      <Space wrap align="start">
        <Form.Item name="direction" label={t.direction} rules={required}>
          <Radio.Group disabled={locked} optionType="button" options={DIRECTIONS.map((d) => ({ value: d, label: t.directions[d] }))} />
        </Form.Item>
        <Form.Item name="urgency" label={t.urgency} rules={required}>
          <Radio.Group options={URGENCIES.map((u) => ({ value: u, label: t.urgencies[u] }))} />
        </Form.Item>
      </Space>
      <Space wrap align="start">
        <Form.Item name="documentTypeId" label={t.type} rules={required} style={{ minWidth: 240 }}>
          <Select disabled={locked} showSearch optionFilterProp="label" loading={types.isFetching} style={{ width: 240 }}
            options={(types.data ?? []).map((x) => ({ value: x.id, label: `${x.symbol} – ${x.name}` }))} />
        </Form.Item>
        <Form.Item name="departmentId" label={t.department} rules={required} style={{ minWidth: 280 }}>
          <DepartmentSelect disabled={locked} allowClear={false} />
        </Form.Item>
      </Space>
      <Space wrap align="start">
        {typed ? (
          <Form.Item name="number" label={t.number} extra={t.numberHint} rules={incoming ? required : []} style={{ width: 260 }}>
            <Input maxLength={50} placeholder={tx.labels.t12QdBv} />
          </Form.Item>
        ) : (
          <Form.Item label={t.number} extra={numberMode === 'Auto' ? t.numberAutoHint : t.numberNoneHint} style={{ width: 260 }}>
            <Input disabled placeholder={numberMode === 'Auto' ? t.numberAuto : t.numberNone} />
          </Form.Item>
        )}
        <Form.Item name="documentDate" label={t.documentDate} rules={incoming || (typed && number?.trim()) ? required : []}>
          <DatePicker format="DD/MM/YYYY" />
        </Form.Item>
        {incoming && (
          <Form.Item name="receivedDate" label={t.receivedDate}>
            <DatePicker format="DD/MM/YYYY" />
          </Form.Item>
        )}
      </Space>
      <Form.Item name="counterparty" label={incoming ? t.counterpartyIn : t.counterpartyOut} rules={incoming ? required : []}>
        <Input maxLength={255} />
      </Form.Item>
      <Form.Item name="summary" label={t.summary}>
        <Input.TextArea rows={2} maxLength={2000} showCount />
      </Form.Item>
      {/* LN-C15: chọn văn bản đã phát hành bị thay thế; khi phát hành bản này, bản cũ tự chuyển "Bị thay thế". */}
      <Form.Item name="replacesDocumentId" label={t.replaces} extra={t.replacesHint}>
        <DocumentSelect allowUpload={false} disabled={locked} />
      </Form.Item>
    </>
  );
}
