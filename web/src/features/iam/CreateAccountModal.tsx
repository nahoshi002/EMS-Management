import { Alert, Form, Input, Modal, Radio, Typography } from 'antd';
import { useState } from 'react';
import { api, unwrap, type Schemas } from '@/api/client';
import { EmployeeSelect } from '@/shared/pickers';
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
          <EmployeeSelect />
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
