import { Button, Col, DatePicker, Form, Input, InputNumber, Row, Space } from 'antd';
import type { Dayjs } from 'dayjs';
import type { Schemas } from '@/api/client';
import { vi } from '@/i18n/vi';
import { dayjs, fromDateOnly, toDateOnly } from '@/shared/dates';

export interface PlanValues {
  objective: string;
  scope: string;
  deliverables: string;
  range: [Dayjs, Dayjs | null];
  budgetAmount: number | null;
  currencyCode: string | null;
  changeReason?: string | null;
  milestones: { milestoneId?: string | null; name: string; dueDate: Dayjs }[];
}

const required = [{ required: true, message: vi.common.required }];

export function planToRequest(v: PlanValues): Schemas['SavePlanRequest'] {
  return {
    objective: v.objective,
    scope: v.scope,
    deliverables: v.deliverables,
    startDate: toDateOnly(v.range[0]) ?? '',
    endDate: toDateOnly(v.range[1]),
    budgetAmount: v.budgetAmount ?? null,
    currencyCode: v.currencyCode || null,
    changeReason: v.changeReason || null,
    milestones: (v.milestones ?? []).map((m) => ({ milestoneId: m.milestoneId ?? null, name: m.name, dueDate: toDateOnly(m.dueDate) ?? '' })),
  };
}

/** Giá trị biểu mẫu từ một phiên bản kế hoạch (bản đang soạn hoặc bản hiện hành để lập thay đổi). */
export function planToValues(view: Schemas['BaselineViewDto'], keepReason = true): PlanValues {
  const b = view.baseline;
  return {
    objective: b.objective,
    scope: b.scope,
    deliverables: b.deliverables,
    range: [fromDateOnly(b.startDate) ?? dayjs(), fromDateOnly(b.endDate)],
    budgetAmount: b.budgetAmount,
    currencyCode: b.currencyCode,
    changeReason: keepReason ? b.changeReason : null,
    milestones: view.plan.milestones.map((m) => ({ milestoneId: m.milestoneId, name: m.name, dueDate: fromDateOnly(m.dueDate) ?? dayjs() })),
  };
}

/** FR-PRJ-001/005: mục tiêu, phạm vi, đầu ra, thời gian, kinh phí, mốc (+ lý do thay đổi với bản sau). */
export function PlanFields({ showReason }: { showReason: boolean }) {
  return (
    <>
      <Form.Item name="objective" label={vi.prj.objective} rules={required}><Input.TextArea rows={2} /></Form.Item>
      <Form.Item name="scope" label={vi.prj.scope} rules={required}><Input.TextArea rows={2} /></Form.Item>
      <Form.Item name="deliverables" label={vi.prj.deliverables} rules={required}><Input.TextArea rows={2} /></Form.Item>
      <Row gutter={12}>
        <Col span={12}>
          <Form.Item name="range" label={vi.time.dateRange} rules={required}>
            <DatePicker.RangePicker format="DD/MM/YYYY" allowEmpty={[false, true]} style={{ width: '100%' }} />
          </Form.Item>
        </Col>
        <Col span={8}><Form.Item name="budgetAmount" label={vi.prj.budget}><InputNumber min={0} style={{ width: '100%' }} /></Form.Item></Col>
        <Col span={4}><Form.Item name="currencyCode" label={vi.fin.currency}><Input maxLength={3} /></Form.Item></Col>
      </Row>
      {showReason && (
        <Form.Item name="changeReason" label={vi.prj.changeReason} rules={required}><Input.TextArea rows={2} /></Form.Item>
      )}
      <Form.List name="milestones">
        {(fields, { add, remove }) => (
          <>
            {fields.map((field) => (
              <Space key={field.key} align="start">
                <Form.Item name={[field.name, 'milestoneId']} hidden><Input /></Form.Item>
                <Form.Item name={[field.name, 'name']} rules={required}><Input placeholder={vi.prj.milestones} style={{ width: 320 }} /></Form.Item>
                <Form.Item name={[field.name, 'dueDate']} rules={required}><DatePicker format="DD/MM/YYYY" /></Form.Item>
                <Button danger onClick={() => remove(field.name)}>−</Button>
              </Space>
            ))}
            <Button onClick={() => add({ name: '', dueDate: dayjs().add(1, 'month') })}>{vi.prj.addMilestone}</Button>
          </>
        )}
      </Form.List>
    </>
  );
}
