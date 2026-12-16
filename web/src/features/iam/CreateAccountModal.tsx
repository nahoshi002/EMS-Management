import { useQuery } from '@tanstack/react-query';
import { Alert, Form, Input, Modal, Radio, Select, Typography } from 'antd';
import { useState } from 'react';
import { api, unwrap, type Schemas } from '@/api/client';
import { useApiMutation } from '@/shared/useApiMutation';
import { tx } from '@/i18n';

type Mode = 'Generate' | 'Manual';
interface Values {
  loginName: string;
  employeeId: string;
  passwordMode: Mode;
  password?: string;
  confirm?: string;
}

/** Chính sách KT-01 (cùng quy tắc máy chủ kiểm lại): ≥ 8 ký tự, có chữ hoa, có ký tự đặc biệt, không chứa tên đăng nhập. */
export function passwordProblem(password: string, login: string): string | null {
  if (password.length < 8 || !/[A-ZÀ-Ỹ]/.test(password) || /^[\p{L}\p{N}]+$/u.test(password)) return tx.user.create.weak;
  if (login && password.toLowerCase().includes(login.trim().toLowerCase())) return tx.user.create.weak;
  return null;
}

/**
 * Chọn nhân viên cho tài khoản mới qua tra cứu gọn của IAM (chủ dự án chốt 2026-12-10): chỉ cần quyền tạo tài khoản, không cần quyền xem hồ sơ
 * nhân viên (AC12) – máy chủ chỉ trả mã + họ tên. Nhân viên đã có tài khoản đang hoạt động hiện mờ, không chọn được.
 */
export function AccountEmployeeSelect({ value, onChange }: { value?: string; onChange?: (value: string | undefined) => void }) {
  const [search, setSearch] = useState('');
  const [picked, setPicked] = useState<{ value: string; label: string } | null>(null);
  const term = search.trim();
  const q = useQuery({
    queryKey: ['user', 'accountEmployees', term],
    queryFn: () => unwrap(api.GET('/api/v1/User/Account/Employee_Lookup', { params: { query: { Search: term } } })),
    enabled: term.length >= 2,
    staleTime: 15_000,
  });
  const options = (term.length >= 2 ? q.data ?? [] : []).map((e) => ({
    value: e.employeeId,
    label: e.hasActiveAccount ? `${e.code} · ${e.name} (${tx.user.create.hasAccount})` : `${e.code} · ${e.name}`,
    disabled: e.hasActiveAccount,
  }));
  if (value && picked?.value === value && !options.some((o) => o.value === value)) options.unshift({ ...picked, disabled: false });
  return (
    <Select
      showSearch
      allowClear
      filterOption={false}
      onSearch={setSearch}
      loading={q.isFetching}
      options={options}
      placeholder={tx.shared.searchEmployee}
      notFoundContent={term.length < 2 ? tx.shared.searchPersonHint : undefined}
      value={value}
      data-testid="account-employee"
      onChange={(v: string | undefined, option) => {
        const o = Array.isArray(option) ? undefined : option;
        setPicked(v && o ? { value: v, label: String(o.label) } : null);
        onChange?.(v);
        setSearch('');
      }}
    />
  );
}

/**
 * Tạo tài khoản nhân viên kèm mật khẩu ban đầu trong một bước (chủ dự án chốt 2026-12-10): hệ thống sinh mật khẩu tạm (hiện MỘT lần) hoặc người tạo tự
 * nhập; người dùng buộc đổi ở lần đăng nhập đầu. Máy chủ kiểm lại chính sách và quyền (tạo tài khoản + cấp mật khẩu tạm).
 */
export function CreateAccountModal({ open, onClose, onCreated }: { open: boolean; onClose: () => void; onCreated: (login: string) => void }) {
  const [form] = Form.useForm<Values>();
  const [done, setDone] = useState<Schemas['CreatedAccountDto'] | null>(null);
  const mode = Form.useWatch('passwordMode', form) ?? 'Generate';

  const create = useApiMutation(
    (v: Values) => unwrap(api.POST('/api/v1/User/Account', {
      body: { loginName: v.loginName.trim(), employeeId: v.employeeId, passwordMode: v.passwordMode, password: v.passwordMode === 'Manual' ? v.password ?? null : null },
    })),
    {
      invalidate: [['user']],
      onSuccess: (r) => {
        setDone(r);
        onCreated(r.user.loginName);
      },
    },
  );

  const close = () => {
    setDone(null);
    form.resetFields();
    onClose();
  };

  if (done) {
    return (
      <Modal open={open} title={tx.user.create.doneTitle(done.user.loginName)} onCancel={close} onOk={close} cancelButtonProps={{ style: { display: 'none' } }}
        okText={tx.common.close} destroyOnHidden>
        {done.temporaryPassword ? (
          <>
            <Alert type="warning" showIcon message={tx.user.tempPasswordOnce} style={{ marginBottom: 16 }} />
            <Typography.Paragraph copyable code style={{ fontSize: 18 }} data-testid="created-password">{done.temporaryPassword}</Typography.Paragraph>
          </>
        ) : (
          <Alert type="success" showIcon message={tx.user.create.doneManual} style={{ marginBottom: 16 }} />
        )}
        <Typography.Text type="secondary">{tx.user.create.nextRoles}</Typography.Text>
      </Modal>
    );
  }

  return (
    <Modal open={open} title={tx.user.create.title} onCancel={close} okText={tx.common.save} confirmLoading={create.isPending} destroyOnHidden
      onOk={() => void form.validateFields().then((v) => create.mutate(v), () => undefined /* lỗi đã hiện dưới từng ô */)}>
      <Form form={form} layout="vertical" preserve={false} initialValues={{ passwordMode: 'Generate' }} autoComplete="off">
        <Form.Item name="employeeId" label={tx.user.employee} extra={tx.user.create.employeeHint} rules={[{ required: true, message: tx.common.required }]}>
          <AccountEmployeeSelect />
        </Form.Item>
        <Form.Item name="loginName" label={tx.user.loginName} rules={[{ required: true, whitespace: true, message: tx.common.required }, { max: 100 }]}>
          <Input autoComplete="off" />
        </Form.Item>
        <Form.Item name="passwordMode" label={tx.user.create.passwordMode}>
          <Radio.Group options={[{ value: 'Generate', label: tx.user.create.generate }, { value: 'Manual', label: tx.user.create.manual }]} />
        </Form.Item>
        {mode === 'Manual' && (
          <>
            <Form.Item name="password" label={tx.user.create.password} extra={tx.user.create.policy} dependencies={['loginName']}
              rules={[
                { required: true, message: tx.common.required },
                ({ getFieldValue }) => ({
                  validator: (_, v: string | undefined) => {
                    const problem = v ? passwordProblem(v, getFieldValue('loginName') ?? '') : null;
                    return problem ? Promise.reject(new Error(problem)) : Promise.resolve();
                  },
                }),
              ]}>
              <Input.Password autoComplete="new-password" maxLength={128} />
            </Form.Item>
            <Form.Item name="confirm" label={tx.user.create.confirm} dependencies={['password']}
              rules={[
                { required: true, message: tx.common.required },
                ({ getFieldValue }) => ({
                  validator: (_, v: string | undefined) => (!v || v === getFieldValue('password') ? Promise.resolve() : Promise.reject(new Error(tx.user.create.mismatch))),
                }),
              ]}>
              <Input.Password autoComplete="new-password" maxLength={128} />
            </Form.Item>
          </>
        )}
        {mode === 'Generate' && <Typography.Text type="secondary">{tx.user.create.policy}</Typography.Text>}
      </Form>
    </Modal>
  );
}
