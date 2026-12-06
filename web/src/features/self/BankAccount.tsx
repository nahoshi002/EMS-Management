import { useState } from 'react';
import { Alert, Button, Descriptions, Form, Input, Modal, Select, Space, Spin, Table, Tag, Typography } from 'antd';
import { useQuery } from '@tanstack/react-query';
import { api, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { formatDateTime } from '@/shared/dates';
import { FormModal } from '@/shared/FormModal';
import { StatusTag } from '@/shared/StatusTag';
import { required } from '@/shared/forms';
import { tx } from '@/i18n';

type BankAccount = Schemas['EmployeeBankAccountViewDto'];

/** Kết quả tra tên qua ngân hàng (B1/G9): khác tên chỉ cảnh báo, không chặn. */
export function NameCheckTag({ account }: { account: BankAccount }) {
  const t = tx.self.bank;
  const tone = account.nameCheck === 'Matched' ? 'green' : account.nameCheck === 'Mismatch' || account.nameCheck === 'Not_Found' ? 'red' : 'default';
  return (
    <Space size={4} wrap>
      <Tag color={tone}>{t.nameChecks[account.nameCheck] ?? account.nameCheck}</Tag>
      {!account.nameMatches && <Tag color="orange">{t.nameDiffers}</Tag>}
    </Space>
  );
}

function AccountDetails({ account }: { account: BankAccount }) {
  const t = tx.self.bank;
  return (
    <Descriptions size="small" bordered column={1}>
      <Descriptions.Item label={t.bank}>{account.bankName}</Descriptions.Item>
      <Descriptions.Item label={t.number}>{account.number}</Descriptions.Item>
      <Descriptions.Item label={t.holder}>{account.holderName}</Descriptions.Item>
      <Descriptions.Item label={t.nameCheck}><NameCheckTag account={account} /></Descriptions.Item>
      {account.bankHolderName && <Descriptions.Item label={t.bankHolder}>{account.bankHolderName}</Descriptions.Item>}
      <Descriptions.Item label={tx.common.status}><StatusTag status={account.status} /></Descriptions.Item>
    </Descriptions>
  );
}

interface DeclareValues { bankCode: string; accountNumber: string; holderName: string; reason?: string }

/**
 * Khai tài khoản nhận lương (bước 7 – 2026-12-06): lập đề nghị sửa thông tin (nháp) cần chứng từ có tên chủ tài khoản; hệ thống tra tên qua ngân hàng nếu đã
 * kết nối. Tải chứng từ và trình duyệt ở bảng đề nghị.
 */
export function DeclareBankAccountModal({ open, onClose }: { open: boolean; onClose: () => void }) {
  const t = tx.self.bank;
  const banks = useQuery({ queryKey: ['bank'], enabled: open, queryFn: () => unwrap(api.GET('/api/v1/Bank')) });
  const [result, setResult] = useState<BankAccount | null>(null);
  return (
    <>
      <FormModal<DeclareValues> open={open} width={560} title={t.declare}
        extra={<Typography.Paragraph type="secondary">{t.declareHint}</Typography.Paragraph>}
        onSubmit={async (v) => {
          const created = await unwrap(api.POST('/api/v1/Employee_Change_Request/Bank_Account', {
            body: { bankCode: v.bankCode, accountNumber: v.accountNumber.trim(), holderName: v.holderName, reason: v.reason?.trim() || null },
          }));
          setResult(created);
          return created;
        }}
        invalidate={[['myProfile'], ['changeRequest'], ['myBankAccounts']]} onClose={onClose}>
        <Form.Item name="bankCode" label={t.bank} rules={required}>
          <Select loading={banks.isLoading} options={(banks.data ?? []).map((b) => ({ value: b.code, label: `${b.shortName} (${b.bin})` }))} />
        </Form.Item>
        <Form.Item name="accountNumber" label={t.number} rules={[...required, { pattern: /^\d{6,19}$/, message: t.numberRule }]}>
          <Input inputMode="numeric" maxLength={19} />
        </Form.Item>
        <Form.Item name="holderName" label={t.holder} rules={required} extra={t.holderHint}><Input /></Form.Item>
        <Form.Item name="reason" label={tx.self.reason}><Input.TextArea rows={2} /></Form.Item>
      </FormModal>
      <Modal open={result !== null} title={t.declared} onCancel={() => setResult(null)} footer={<Button type="primary" onClick={() => setResult(null)}>{tx.common.close}</Button>}>
        {result && (
          <Space direction="vertical" style={{ width: '100%' }}>
            {(!result.nameMatches || result.nameCheck === 'Mismatch' || result.nameCheck === 'Not_Found') &&
              <Alert type="warning" showIcon message={t.nameWarning} />}
            <AccountDetails account={result} />
            <Alert type="info" showIcon message={t.nextStep} />
          </Space>
        )}
      </Modal>
    </>
  );
}

/** Bảng tài khoản nhận lương (đang dùng, chờ duyệt, lịch sử – không xóa). */
export function BankAccountTable({ rows, loading }: { rows: BankAccount[]; loading?: boolean }) {
  const t = tx.self.bank;
  return (
    <Table<BankAccount> size="small" rowKey="id" loading={loading} dataSource={rows} pagination={false} columns={[
      { title: t.bank, dataIndex: 'bankName', width: 130 },
      { title: t.number, dataIndex: 'number', width: 170 },
      { title: t.holder, dataIndex: 'holderName' },
      { title: t.nameCheck, render: (_, a) => <NameCheckTag account={a} /> },
      { title: tx.common.status, dataIndex: 'status', width: 130, render: (s: string) => <StatusTag status={s} /> },
      { title: t.activatedAt, dataIndex: 'activatedAt', width: 150, render: formatDateTime },
    ]} />
  );
}

/** Tab "Tài khoản nhận lương" ở Hồ sơ của tôi. */
export function MyBankAccounts({ canDeclare }: { canDeclare: boolean }) {
  const [declaring, setDeclaring] = useState(false);
  const q = useQuery({ queryKey: ['myBankAccounts'], queryFn: () => unwrap(api.GET('/api/v1/My_Profile/Bank_Account')) });
  return (
    <Space direction="vertical" style={{ width: '100%' }}>
      {canDeclare && <Button onClick={() => setDeclaring(true)}>{tx.self.bank.declare}</Button>}
      {q.error ? <Alert type="error" showIcon message={errorMessage(q.error)} /> : <BankAccountTable rows={q.data ?? []} loading={q.isLoading} />}
      <DeclareBankAccountModal open={declaring} onClose={() => setDeclaring(false)} />
    </Space>
  );
}

/** Tài khoản đi kèm một đề nghị – người duyệt đối chiếu (số TK che khi không có HR.Employee.BankAccount). */
export function BankAccountViewModal({ requestId, onClose }: { requestId: string | null; onClose: () => void }) {
  const q = useQuery({
    queryKey: ['changeRequest', requestId, 'bank'], enabled: requestId !== null,
    queryFn: () => unwrap(api.GET('/api/v1/Employee_Change_Request/{id}/Bank_Account', { params: { path: { id: requestId! } } })),
  });
  return (
    <Modal open={requestId !== null} title={tx.self.bank.viewTitle} footer={null} onCancel={onClose} destroyOnHidden>
      {q.error ? <Alert type="error" showIcon message={errorMessage(q.error)} /> : !q.data ? <Spin /> : (
        <Space direction="vertical" style={{ width: '100%' }}>
          {(!q.data.nameMatches || q.data.nameCheck === 'Mismatch' || q.data.nameCheck === 'Not_Found') &&
            <Alert type="warning" showIcon message={tx.self.bank.reviewWarning} />}
          <AccountDetails account={q.data} />
          {q.data.masked && <Typography.Text type="secondary">{tx.self.bank.maskedHint}</Typography.Text>}
        </Space>
      )}
    </Modal>
  );
}

/** Hộp duyệt: đề nghị kèm tài khoản nhận lương → cảnh báo + nút xem; đề nghị khác (404) → không hiện gì. */
export function BankAccountLink({ requestId }: { requestId: string }) {
  const [open, setOpen] = useState(false);
  const q = useQuery({
    queryKey: ['changeRequest', requestId, 'bank'], retry: false,
    queryFn: () => unwrap(api.GET('/api/v1/Employee_Change_Request/{id}/Bank_Account', { params: { path: { id: requestId } } })),
  });
  if (!q.data) return null;
  const warn = !q.data.nameMatches || q.data.nameCheck === 'Mismatch' || q.data.nameCheck === 'Not_Found';
  return (
    <>
      <Alert type={warn ? 'warning' : 'info'} showIcon style={{ marginBottom: 12 }}
        message={warn ? tx.self.bank.reviewWarning : `${q.data.bankName} ${q.data.number} – ${q.data.holderName}`}
        action={<Button size="small" onClick={() => setOpen(true)}>{tx.self.bank.open}</Button>} />
      <BankAccountViewModal requestId={open ? requestId : null} onClose={() => setOpen(false)} />
    </>
  );
}
