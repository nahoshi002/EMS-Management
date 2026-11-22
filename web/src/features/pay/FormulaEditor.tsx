import { useQuery } from '@tanstack/react-query';
import { Button, Card, Checkbox, Col, Descriptions, Form, Input, InputNumber, Row, Select, Space, Table, Tag, Typography } from 'antd';
import { api, unwrap } from '@/api/client';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { vi } from '@/i18n/vi';
import { formatAmount } from '@/shared/format';

/**
 * Công thức lương khai báo (PayrollFormula, FR-PAY-002) nhập bằng form thay cho JSON thô (ui-gaps 2026-11-22). Máy chủ vẫn nhận/lưu đúng JSON cũ:
 * standardDays, standardHoursPerDay, baseSalaryByPosition {mã vị trí: lương}, paidLeaveTypes, allowances [{code, amount, positions, prorated}],
 * overtimeMultiplier, deductions [{code, rate 0–1, base BaseSalary|Gross}], anomalyChangeRatio (0–1).
 */
export interface FormulaValues {
  standardDays: number;
  standardHoursPerDay: number;
  overtimeMultiplier: number;
  anomalyPercent: number;
  paidLeaveTypes: string[];
  baseSalaries: { position: string; amount: number }[];
  allowances: { code: string; amount: number; positions?: string[]; prorated?: boolean }[];
  /** base trống = lương cơ bản (mặc định của máy chủ). */
  deductions: { code: string; ratePercent: number; base?: 'BaseSalary' | 'Gross' }[];
}

interface FormulaJson {
  standardDays?: number;
  standardHoursPerDay?: number;
  baseSalaryByPosition?: Record<string, number>;
  paidLeaveTypes?: string[];
  allowances?: { code: string; amount: number; positions?: string[] | null; prorated?: boolean }[];
  overtimeMultiplier?: number;
  deductions?: { code: string; rate: number; base?: 'BaseSalary' | 'Gross' }[];
  anomalyChangeRatio?: number;
}

const pct = (ratio: number) => Math.round(ratio * 10000) / 100;

/** Giá trị mặc định = mặc định của máy chủ; bậc lương phải tự khai. */
export const DEFAULT_FORMULA: FormulaValues = {
  standardDays: 26, standardHoursPerDay: 8, overtimeMultiplier: 1.5, anomalyPercent: 20, paidLeaveTypes: ['Annual', 'Sick'],
  baseSalaries: [{ amount: 0 } as FormulaValues['baseSalaries'][number]], allowances: [], deductions: [],
};

export function parseFormula(raw: string | null | undefined): FormulaJson | null {
  if (!raw) return null;
  try {
    return JSON.parse(raw) as FormulaJson;
  } catch {
    return null;
  }
}

export function toFormulaValues(raw: string | null | undefined): FormulaValues {
  const f = parseFormula(raw);
  if (!f) return DEFAULT_FORMULA;
  return {
    standardDays: f.standardDays ?? 26,
    standardHoursPerDay: f.standardHoursPerDay ?? 8,
    overtimeMultiplier: f.overtimeMultiplier ?? 1.5,
    anomalyPercent: pct(f.anomalyChangeRatio ?? 0.2),
    paidLeaveTypes: f.paidLeaveTypes ?? ['Annual', 'Sick'],
    baseSalaries: Object.entries(f.baseSalaryByPosition ?? {}).map(([position, amount]) => ({ position, amount })),
    allowances: (f.allowances ?? []).map((a) => ({ code: a.code, amount: a.amount, positions: a.positions ?? [], prorated: a.prorated ?? false })),
    deductions: (f.deductions ?? []).map((d) => ({ code: d.code, ratePercent: pct(d.rate), base: d.base ?? 'BaseSalary' })),
  };
}

export function fromFormulaValues(v: FormulaValues): FormulaJson {
  return {
    standardDays: v.standardDays,
    standardHoursPerDay: v.standardHoursPerDay,
    baseSalaryByPosition: Object.fromEntries((v.baseSalaries ?? []).filter((b) => b.position?.trim()).map((b) => [b.position.trim(), b.amount ?? 0])),
    paidLeaveTypes: v.paidLeaveTypes ?? [],
    allowances: (v.allowances ?? []).map((a) => ({
      code: a.code.trim(), amount: a.amount ?? 0, ...(a.positions?.length ? { positions: a.positions } : {}), prorated: !!a.prorated,
    })),
    overtimeMultiplier: v.overtimeMultiplier,
    deductions: (v.deductions ?? []).map((d) => ({ code: d.code.trim(), rate: Math.round((d.ratePercent ?? 0) * 100) / 10000, base: d.base ?? 'BaseSalary' })),
    anomalyChangeRatio: Math.round((v.anomalyPercent ?? 0) * 100) / 10000,
  };
}

/** Mã vị trí (Position.Code) cho bậc lương/phụ cấp – lấy danh mục vị trí khi có quyền đọc, vẫn gõ được mã khác. */
function usePositionCodes() {
  const { can } = useAuth();
  const q = useQuery({
    queryKey: ['position', 'codes'],
    queryFn: () => unwrap(api.GET('/api/v1/Position', { params: { query: { Page_Size: 200, Sort_By: 'code' } } })),
    enabled: can(P.position.read),
    staleTime: 60_000,
  });
  return (q.data?.items ?? []).map((p) => ({ value: p.code, label: `${p.code} · ${p.name}` }));
}

const t = () => vi.pay.formulaForm;
const required = [{ required: true, message: vi.common.required }];

/** Các ô của công thức, đặt dưới tên trường <paramref name="name"/> của form cha. */
export function FormulaFields({ name }: { name: string }) {
  const positions = usePositionCodes();
  const leaveTypes = Object.entries(t().leaveTypes).map(([value, label]) => ({ value, label: `${value} · ${label}` }));
  return (
    <>
      <Row gutter={12}>
        <Col span={6}><Form.Item name={[name, 'standardDays']} label={t().standardDays} rules={required}><InputNumber min={1} max={31} style={{ width: '100%' }} /></Form.Item></Col>
        <Col span={6}><Form.Item name={[name, 'standardHoursPerDay']} label={t().standardHours} rules={required}><InputNumber min={1} max={24} style={{ width: '100%' }} /></Form.Item></Col>
        <Col span={6}><Form.Item name={[name, 'overtimeMultiplier']} label={t().overtime} rules={required}><InputNumber min={1} step={0.1} style={{ width: '100%' }} /></Form.Item></Col>
        <Col span={6}><Form.Item name={[name, 'anomalyPercent']} label={t().anomaly} rules={required}><InputNumber min={0} max={100} suffix="%" style={{ width: "100%" }} /></Form.Item></Col>
      </Row>
      <Form.Item name={[name, 'paidLeaveTypes']} label={t().paidLeave} extra={t().paidLeaveHint}>
        <Select mode="tags" options={leaveTypes} />
      </Form.Item>

      <Card size="small" title={t().baseSalaries} style={{ marginBottom: 12 }}>
        <Form.List name={[name, 'baseSalaries']} rules={[{ validator: async (_, rows?: unknown[]) => { if (!rows?.length) throw new Error(t().baseSalaryRequired); } }]}>
          {(fields, { add, remove }, { errors }) => (
            <>
              {fields.map((field) => (
                <Space key={field.key} align="start">
                  <Form.Item name={[field.name, 'position']} rules={required}>
                    <Select showSearch allowClear placeholder={t().position} options={positions} style={{ width: 280 }} optionFilterProp="label"
                      notFoundContent={null} />
                  </Form.Item>
                  <Form.Item name={[field.name, 'amount']} rules={required}><InputNumber min={0} step={100000} placeholder={t().amount} style={{ width: 180 }} /></Form.Item>
                  <Button danger onClick={() => remove(field.name)}>−</Button>
                </Space>
              ))}
              <Form.ErrorList errors={errors} />
              <Button onClick={() => add({ amount: 0 })}>{t().addBaseSalary}</Button>
            </>
          )}
        </Form.List>
      </Card>

      <Card size="small" title={t().allowances} style={{ marginBottom: 12 }}>
        <Form.List name={[name, 'allowances']}>
          {(fields, { add, remove }) => (
            <>
              {fields.map((field) => (
                <Space key={field.key} align="start" wrap>
                  <Form.Item name={[field.name, 'code']} rules={required}><Input placeholder={t().code} style={{ width: 140 }} /></Form.Item>
                  <Form.Item name={[field.name, 'amount']} rules={required}><InputNumber min={0} step={50000} placeholder={t().amount} style={{ width: 150 }} /></Form.Item>
                  <Form.Item name={[field.name, 'positions']}>
                    <Select mode="multiple" allowClear placeholder={t().allPositions} options={positions} style={{ width: 240 }} optionFilterProp="label" />
                  </Form.Item>
                  <Form.Item name={[field.name, 'prorated']} valuePropName="checked"><Checkbox>{t().prorated}</Checkbox></Form.Item>
                  <Button danger onClick={() => remove(field.name)}>−</Button>
                </Space>
              ))}
              <Button onClick={() => add({ code: '', amount: 0, positions: [], prorated: false })}>{t().addAllowance}</Button>
            </>
          )}
        </Form.List>
      </Card>

      <Card size="small" title={t().deductions}>
        <Form.List name={[name, 'deductions']}>
          {(fields, { add, remove }) => (
            <>
              {fields.map((field) => (
                <Space key={field.key} align="start" wrap>
                  <Form.Item name={[field.name, 'code']} rules={required}><Input placeholder={t().code} style={{ width: 140 }} /></Form.Item>
                  <Form.Item name={[field.name, 'ratePercent']} rules={required}><InputNumber min={0} max={100} step={0.1} suffix="%" aria-label={t().rate} style={{ width: 130 }} /></Form.Item>
                  <Form.Item name={[field.name, 'base']}>
                    <Select style={{ width: 200 }} placeholder={t().bases.BaseSalary} options={Object.entries(t().bases).map(([value, label]) => ({ value, label }))} />
                  </Form.Item>
                  <Button danger onClick={() => remove(field.name)}>−</Button>
                </Space>
              ))}
              <Button onClick={() => add({ code: '', ratePercent: 0, base: 'BaseSalary' })}>{t().addDeduction}</Button>
            </>
          )}
        </Form.List>
      </Card>
    </>
  );
}

/** Tóm tắt công thức để so sánh khi xung đột phiên bản. */
export function summarizeFormula(v: unknown): string {
  const f = v as FormulaValues | undefined;
  if (!f) return '—';
  const salaries = (f.baseSalaries ?? []).map((b) => `${b.position}=${formatAmount(b.amount)}`).join(', ');
  const allowances = (f.allowances ?? []).map((a) => `${a.code} ${formatAmount(a.amount)}`).join(', ');
  const deductions = (f.deductions ?? []).map((d) => `${d.code} ${d.ratePercent}%`).join(', ');
  return [
    `${t().standardDays} ${f.standardDays}`, `${t().overtime} ${f.overtimeMultiplier}`,
    salaries && `${t().baseSalaries}: ${salaries}`, allowances && `${t().allowances}: ${allowances}`, deductions && `${t().deductions}: ${deductions}`,
  ].filter(Boolean).join(' · ');
}

/** Xem công thức đã lưu dưới dạng bảng (thay cho JSON). JSON không đọc được → hiện nguyên văn. */
export function FormulaView({ raw }: { raw: string }) {
  const f = parseFormula(raw);
  if (!f) return <Typography.Paragraph code>{raw}</Typography.Paragraph>;
  const v = toFormulaValues(raw);
  return (
    <Space direction="vertical" style={{ width: '100%' }}>
      <Descriptions size="small" bordered column={2}>
        <Descriptions.Item label={t().standardDays}>{v.standardDays}</Descriptions.Item>
        <Descriptions.Item label={t().standardHours}>{v.standardHoursPerDay}</Descriptions.Item>
        <Descriptions.Item label={t().overtime}>× {v.overtimeMultiplier}</Descriptions.Item>
        <Descriptions.Item label={t().anomaly}>{v.anomalyPercent}%</Descriptions.Item>
        <Descriptions.Item label={t().paidLeave} span={2}>
          <Space size={4} wrap>{v.paidLeaveTypes.map((x) => <Tag key={x}>{t().leaveTypes[x] ?? x}</Tag>)}</Space>
        </Descriptions.Item>
      </Descriptions>
      <Table size="small" rowKey="position" pagination={false} title={() => t().baseSalaries} dataSource={v.baseSalaries}
        columns={[{ title: t().position, dataIndex: 'position' }, { title: t().amount, dataIndex: 'amount', align: 'right', render: (n: number) => formatAmount(n) }]} />
      {v.allowances.length > 0 && (
        <Table size="small" rowKey="code" pagination={false} title={() => t().allowances} dataSource={v.allowances}
          columns={[
            { title: t().code, dataIndex: 'code' },
            { title: t().amount, dataIndex: 'amount', align: 'right', render: (n: number) => formatAmount(n) },
            { title: t().appliesTo, dataIndex: 'positions', render: (p?: string[]) => (p?.length ? p.join(', ') : t().allPositions) },
            { title: t().prorated, dataIndex: 'prorated', render: (b?: boolean) => (b ? vi.common.yes : vi.common.no) },
          ]} />
      )}
      {v.deductions.length > 0 && (
        <Table size="small" rowKey="code" pagination={false} title={() => t().deductions} dataSource={v.deductions}
          columns={[
            { title: t().code, dataIndex: 'code' },
            { title: t().rate, dataIndex: 'ratePercent', align: 'right', render: (n: number) => `${n}%` },
            { title: t().base, dataIndex: 'base', render: (b: string) => t().bases[b] ?? b },
          ]} />
      )}
    </Space>
  );
}

/** Khoản phát sinh của ca chạy thử (mã → số tiền), thay ô JSON {"THUONG": 500000}. */
export function ItemAmountsField({ name }: { name: (string | number)[] }) {
  return (
    <Form.List name={name}>
      {(fields, { add, remove }) => (
        <Space direction="vertical" size={4}>
          {fields.map((field) => (
            <Space key={field.key} size={4}>
              <Form.Item noStyle name={[field.name, 'code']} rules={required}><Input placeholder={t().code} style={{ width: 110 }} /></Form.Item>
              <Form.Item noStyle name={[field.name, 'amount']} rules={required}><InputNumber placeholder={t().amount} style={{ width: 130 }} /></Form.Item>
              <Button size="small" danger onClick={() => remove(field.name)}>−</Button>
            </Space>
          ))}
          <Button size="small" onClick={() => add({ code: '', amount: 0 })}>{t().addItem}</Button>
        </Space>
      )}
    </Form.List>
  );
}

export const itemsToRecord = (items?: { code: string; amount: number }[]) =>
  items?.length ? Object.fromEntries(items.filter((i) => i.code?.trim()).map((i) => [i.code.trim(), i.amount ?? 0])) : null;
