import { useQuery } from '@tanstack/react-query';
import { Button, Card, Checkbox, DatePicker, Dropdown, Form, Input, InputNumber, Select, Space, Switch } from 'antd';
import type { Dayjs } from 'dayjs';
import { api, unwrap } from '@/api/client';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { vi } from '@/i18n/vi';
import { dayjs } from '@/shared/dates';
import { filterOption, useUserOptions } from '@/shared/lookups';

const required = [{ required: true, message: vi.common.required }];

/**
 * Một bước theo cấu trúc WorkflowPlan (NV-02): nguồn người duyệt Role / DepartmentManager / Users / ManagerLevel (theo cấp – 2026-11-28),
 * điều kiện minAmount và categories (chỉ áp dụng cho loại hồ sơ).
 */
export interface StepValues {
  code: string;
  name?: string;
  order: number;
  approverType: 'Role' | 'DepartmentManager' | 'Users' | 'ManagerLevel';
  roleCode?: string;
  userIds?: string[];
  level?: ManagerLevel;
  minAmount?: number | null;
  categories?: string[];
  /** Chốt 2026-11-28: lãnh đạo đơn vị tự trình vẫn phải qua bước này (mặc định: lãnh đạo trình thì duyệt luôn). */
  requiredForLeaders?: boolean;
}

export type ManagerLevel = 'Unit' | 'Parent' | 'Top' | 'Branch';
export const MANAGER_LEVELS: ManagerLevel[] = ['Unit', 'Parent', 'Top', 'Branch'];

export interface PlanValues {
  forbidSelfFinalApproval: boolean;
  effectiveFrom: Dayjs;
  steps: StepValues[];
}

interface PlanJson {
  forbidSelfFinalApproval?: boolean;
  steps?: {
    code: string; name?: string | null; order: number; minAmount?: number | null; categories?: string[] | null; requiredForLeaders?: boolean;
    approver: { type: StepValues['approverType']; roleCode?: string | null; userIds?: string[]; level?: ManagerLevel | null };
  }[];
}

export function planToJson(v: PlanValues): PlanJson {
  return {
    forbidSelfFinalApproval: v.forbidSelfFinalApproval,
    steps: (v.steps ?? []).map((s) => ({
      code: s.code.trim(),
      name: s.name?.trim() || null,
      order: s.order,
      minAmount: s.minAmount ?? null,
      ...(s.categories?.length ? { categories: s.categories.map((c) => c.trim()).filter(Boolean) } : {}),
      ...(s.requiredForLeaders ? { requiredForLeaders: true } : {}),
      approver: {
        type: s.approverType,
        ...(s.approverType === 'Role' ? { roleCode: s.roleCode } : {}),
        ...(s.approverType === 'Users' ? { userIds: s.userIds ?? [] } : {}),
        ...(s.approverType === 'ManagerLevel' ? { level: s.level } : {}),
      },
    })),
  };
}

/** Đọc JSON đã lưu về giá trị biểu mẫu; JSON không đọc được → biểu mẫu trống (máy chủ vẫn kiểm tra khi lưu). */
export function jsonToPlan(definition: string, effectiveFrom: string): PlanValues {
  let doc: PlanJson = {};
  try { doc = JSON.parse(definition) as PlanJson; } catch { /* để trống */ }
  return {
    forbidSelfFinalApproval: doc.forbidSelfFinalApproval ?? true,
    effectiveFrom: dayjs(effectiveFrom),
    steps: (doc.steps ?? []).map((s) => ({
      code: s.code, name: s.name ?? undefined, order: s.order, minAmount: s.minAmount ?? null, categories: s.categories ?? [], requiredForLeaders: s.requiredForLeaders ?? false,
      approverType: s.approver.type, roleCode: s.approver.roleCode ?? undefined, userIds: s.approver.userIds ?? [],
      level: s.approver.level ?? undefined,
    })),
  };
}

export const emptyPlan = (): Partial<PlanValues> => ({
  forbidSelfFinalApproval: true,
  effectiveFrom: dayjs(),
  steps: levelSteps(1),
});

/** Chuỗi duyệt tuần tự theo cấp: 1 = trưởng khoa/phòng; 2 = + đơn vị cấp trên; 3 = + cấp cao nhất; 4 = + chi nhánh. */
export function levelSteps(count: number): StepValues[] {
  return MANAGER_LEVELS.slice(0, count).map((level, i) => ({
    code: `CAP_${i + 1}`, name: vi.sys.managerLevels[level], order: i + 1, approverType: 'ManagerLevel', level,
  }));
}

function RoleCodeSelect(props: { value?: string; onChange?: (v: string) => void }) {
  const { can } = useAuth();
  const q = useQuery({
    queryKey: ['role', 'codes'],
    queryFn: () => unwrap(api.GET('/api/v1/Role', { params: { query: { Page_Size: 200, Sort_By: 'code', Status: 'Active' } } })),
    enabled: can(P.role.read),
    staleTime: 60_000,
  });
  if (!can(P.role.read)) return <Input {...props} onChange={(e) => props.onChange?.(e.target.value)} />;
  return <Select showSearch filterOption={filterOption} {...props} options={(q.data?.items ?? []).map((r) => ({ value: r.code, label: `${r.code} – ${r.name}` }))} />;
}

/**
 * Trình soạn các bước duyệt – cùng thứ tự chạy song song; bước có minAmount chỉ áp dụng khi số tiền hồ sơ ≥ mức đó; bước có
 * "chỉ áp dụng cho loại" chỉ chạy với loại hồ sơ đó. Nút mẫu tạo chuỗi duyệt theo cấp quản lý (2026-11-28).
 */
export function PlanEditor() {
  const users = useUserOptions();
  return (
    <>
      <Space wrap>
        <Form.Item name="effectiveFrom" label={vi.sys.effectiveFrom} rules={required}><DatePicker showTime={{ format: 'HH:mm' }} format="DD/MM/YYYY HH:mm" /></Form.Item>
        <Form.Item name="forbidSelfFinalApproval" valuePropName="checked" label=" "><Checkbox>{vi.sys.forbidSelf}</Checkbox></Form.Item>
      </Space>
      <Form.List name="steps" rules={[{ validator: async (_, v?: unknown[]) => { if (!v?.length) throw new Error(vi.common.required); } }]}>
        {(fields, { add, remove }, { errors }) => (
          <Space direction="vertical" style={{ width: '100%' }}>
            {fields.map((f) => (
              <Card key={f.key} size="small" extra={<Button size="small" danger onClick={() => remove(f.name)}>{vi.labels.xoaBuoc}</Button>}>
                <Space wrap align="start">
                  <Form.Item preserve name={[f.name, 'code']} label={vi.sys.stepCode} rules={[...required, { max: 50 }]}><Input style={{ width: 140 }} /></Form.Item>
                  <Form.Item preserve name={[f.name, 'name']} label={vi.sys.stepName}><Input style={{ width: 200 }} /></Form.Item>
                  <Form.Item preserve name={[f.name, 'order']} label={vi.sys.order} rules={required} tooltip={vi.sys.orderHint}><InputNumber min={1} /></Form.Item>
                  <Form.Item preserve name={[f.name, 'minAmount']} label={vi.sys.minAmount}><InputNumber min={0} style={{ width: 160 }} /></Form.Item>
                  <Form.Item preserve name={[f.name, 'categories']} label={vi.sys.categories} tooltip={vi.sys.categoriesHint}>
                    <Select mode="tags" style={{ minWidth: 200 }} tokenSeparators={[',', ' ']} open={false} />
                  </Form.Item>
                  <Form.Item preserve name={[f.name, 'requiredForLeaders']} valuePropName="checked" label={vi.sys.requiredForLeaders} tooltip={vi.sys.requiredForLeadersHint}>
                    <Switch />
                  </Form.Item>
                </Space>
                <Space wrap align="start">
                  <Form.Item preserve name={[f.name, 'approverType']} label={vi.sys.approverType} rules={required}>
                    <Select style={{ width: 230 }} options={Object.entries(vi.sys.approverTypes).map(([value, label]) => ({ value, label }))} />
                  </Form.Item>
                  <Form.Item noStyle shouldUpdate>
                    {({ getFieldValue }) => {
                      const type = getFieldValue(['steps', f.name, 'approverType']) as string | undefined;
                      if (type === 'ManagerLevel') return (
                        <Form.Item preserve name={[f.name, 'level']} label={vi.sys.managerLevel} rules={required}>
                          <Select style={{ width: 240 }} options={MANAGER_LEVELS.map((value) => ({ value, label: vi.sys.managerLevels[value] }))} />
                        </Form.Item>
                      );
                      if (type === 'Role') return <Form.Item preserve name={[f.name, 'roleCode']} label={vi.sys.roleCode} rules={required}><RoleCodeSelect /></Form.Item>;
                      if (type === 'Users') return (
                        <Form.Item preserve name={[f.name, 'userIds']} label={vi.sys.userIds} rules={required}>
                          <Select mode="multiple" style={{ minWidth: 300 }} filterOption={filterOption} options={users.options} />
                        </Form.Item>
                      );
                      return null;
                    }}
                  </Form.Item>
                </Space>
              </Card>
            ))}
            <Space wrap>
              <Button onClick={() => add({ code: `B${fields.length + 1}`, order: fields.length + 1, approverType: 'Role' })}>{vi.sys.addStep}</Button>
              {/* Biểu mẫu cha preserve={false}: các ô bước đặt preserve để ô cũ gỡ ra không xóa giá trị bước mới. */}
              <Dropdown menu={{
                items: MANAGER_LEVELS.map((_, i) => ({ key: String(i + 1), label: vi.sys.levelTemplates(i + 1) })),
                onClick: ({ key }) => {
                  remove(fields.map((x) => x.name));
                  levelSteps(Number(key)).forEach((step) => add(step));
                },
              }}>
                <Button title={vi.sys.levelTemplateHint}>{vi.sys.levelTemplate}</Button>
              </Dropdown>
            </Space>
            <Form.ErrorList errors={errors} />
          </Space>
        )}
      </Form.List>
    </>
  );
}
