import { DownloadOutlined, PlusOutlined, MinusCircleOutlined } from '@ant-design/icons';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { Alert, App, Button, Card, Form, Input, InputNumber, Modal, Select, Space, Switch, Table, Tag, Typography } from 'antd';
import { useState } from 'react';
import { api, downloadFile, ifMatch, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { formatDateTime } from '@/shared/dates';
import { formatAmount } from '@/shared/format';
import { FormModal } from '@/shared/FormModal';
import { ConfirmButton } from '@/shared/PageParts';
import { StatusTag } from '@/shared/StatusTag';
import { useApiMutation } from '@/shared/useApiMutation';
import { required } from '@/shared/forms';
import { tx } from '@/i18n';

// Chi lương qua ngân hàng (bước 7 – chủ dự án chốt 2026-12-06): mẫu tệp chi lương theo ngân hàng (mẫu khởi tạo KHÔNG phải mẫu chính thức), xuất tệp từ lô chi,
// gửi lệnh chi qua API ngân hàng (người có thẩm quyền duyệt OTP/token trên cổng ngân hàng), đối soát và ghi kết quả lô theo ngân hàng.

type Template = Schemas['BankFileTemplateViewDto'];
type Batch = Schemas['PaymentBatchDto'];
type Order = Schemas['BankTransferOrderViewDto'];
type Exclusion = Schemas['PaymentExclusionDto'];
type ExportResult = Schemas['BankFileExportResultDto'];

const FIELDS = ['Sequence', 'AccountNumber', 'HolderName', 'Amount', 'Content', 'BankCode', 'BankName', 'Bin', 'EmployeeCode', 'EmployeeName'] as const;

interface TemplateValues {
  bankCode: string; name: string; format: 'Xlsx' | 'Csv'; columns: { header: string; field: string }[]; contentTemplate: string; maxRows?: number | null;
  isActive: boolean; note?: string | null;
}

function useBanks(enabled = true) {
  return useQuery({ queryKey: ['bank'], enabled, queryFn: () => unwrap(api.GET('/api/v1/Bank')) });
}

/** Màn "Mẫu tệp ngân hàng" (PAY.BankFile.Manage). */
export function BankFileTemplatesPage() {
  const t = tx.pay.bank;
  const { can } = useAuth();
  const canManage = can(P.bankFile.manage);
  const banks = useBanks();
  const [editing, setEditing] = useState<Template | 'new' | null>(null);
  const q = useQuery({ queryKey: ['bankFileTemplate'], queryFn: () => unwrap(api.GET('/api/v1/Bank_File_Template')) });
  const defaults = useApiMutation(() => unwrap(api.POST('/api/v1/Bank_File_Template/Defaults')), { invalidate: [['bankFileTemplate']] });
  const current = editing === 'new' || editing === null ? null : editing;
  return (
    <Card title={t.templates} extra={canManage && (
      <Space>
        <Button onClick={() => defaults.mutate()} loading={defaults.isPending}>{t.createDefaults}</Button>
        <Button type="primary" icon={<PlusOutlined />} onClick={() => setEditing('new')}>{tx.common.create}</Button>
      </Space>
    )}>
      <Alert type="warning" showIcon style={{ marginBottom: 12 }} message={t.officialWarning} />
      <Alert type="info" showIcon style={{ marginBottom: 12 }} message={t.connectionTitle} description={
        <Space wrap>
          {(banks.data ?? []).map((b) => (
            <Tag key={b.code} color={b.canSubmit ? 'green' : 'default'} title={b.problem ?? undefined}>{b.shortName}: {t.modes[b.connectionMode] ?? b.connectionMode}</Tag>
          ))}
        </Space>
      } />
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
      <Table<Template> size="small" rowKey="id" loading={q.isLoading} dataSource={q.data ?? []} pagination={false} columns={[
        { title: t.bankName, dataIndex: 'bankName', width: 120 },
        { title: t.templateName, dataIndex: 'name' },
        { title: t.format, dataIndex: 'format', width: 80 },
        { title: t.columns, render: (_, r) => r.columns.map((c) => c.header).join(' | ') },
        { title: t.maxRows, dataIndex: 'maxRows', width: 110 },
        { title: tx.common.status, dataIndex: 'isActive', width: 110, render: (v: boolean) => <Tag color={v ? 'green' : 'default'}>{v ? t.active : t.inactive}</Tag> },
        { title: '', width: 90, render: (_, r) => canManage && <Button size="small" onClick={() => setEditing(r)}>{tx.common.edit}</Button> },
      ]} />
      <FormModal<TemplateValues>
        open={editing !== null} width={720} title={current ? `${tx.common.edit} · ${current.name}` : t.newTemplate}
        initialValues={current
          ? { ...current, format: current.format as 'Xlsx' | 'Csv', note: current.note ?? undefined }
          : { format: 'Xlsx', isActive: true, contentTemplate: 'Luong T{MM}/{yyyy} {EmployeeCode}',
            columns: [{ header: 'STT', field: 'Sequence' }, { header: 'Số tài khoản', field: 'AccountNumber' }, { header: 'Tên người thụ hưởng', field: 'HolderName' },
              { header: 'Số tiền', field: 'Amount' }, { header: 'Nội dung', field: 'Content' }] }}
        versioned={current ? {
          rowVersion: current.rowVersion,
          reload: async () => {
            const x = (await unwrap(api.GET('/api/v1/Bank_File_Template'))).find((y) => y.id === current.id);
            if (!x) throw new Error(tx.common.notFound);
            return { values: { ...x, format: x.format as 'Xlsx' | 'Csv', note: x.note ?? undefined }, rowVersion: x.rowVersion };
          },
          compare: [
            { name: 'name', label: t.templateName },
            { name: 'contentTemplate', label: t.content },
            { name: 'maxRows', label: t.maxRows },
          ],
        } : undefined}
        onSubmit={(v, rv) => {
          const body = { ...v, maxRows: v.maxRows ?? null, note: v.note?.trim() || null, columns: v.columns ?? [] };
          return current
            ? unwrap(api.PUT('/api/v1/Bank_File_Template/{id}', { params: { path: { id: current.id } }, body, headers: ifMatch(rv ?? current.rowVersion) }))
            : unwrap(api.POST('/api/v1/Bank_File_Template', { body }));
        }}
        invalidate={[['bankFileTemplate']]} onClose={() => setEditing(null)}>
        <Space style={{ width: '100%' }} align="start" wrap>
          <Form.Item name="bankCode" label={t.bankName} rules={required} style={{ width: 200 }}>
            <Select options={(banks.data ?? []).map((b) => ({ value: b.code, label: b.shortName }))} />
          </Form.Item>
          <Form.Item name="format" label={t.format} rules={required} style={{ width: 120 }}>
            <Select options={[{ value: 'Xlsx', label: 'xlsx' }, { value: 'Csv', label: 'csv' }]} />
          </Form.Item>
          <Form.Item name="maxRows" label={t.maxRows} extra={t.maxRowsHint} style={{ width: 200 }}><InputNumber min={1} style={{ width: '100%' }} /></Form.Item>
          <Form.Item name="isActive" label={t.active} valuePropName="checked"><Switch /></Form.Item>
        </Space>
        <Form.Item name="name" label={t.templateName} rules={required}><Input /></Form.Item>
        <Form.Item name="contentTemplate" label={t.content} rules={required} extra={t.contentHint}><Input /></Form.Item>
        <Typography.Text strong>{t.columns}</Typography.Text>
        <Form.List name="columns">
          {(fields, { add, remove }) => (
            <>
              {fields.map((f) => (
                <Space key={f.key} align="baseline" style={{ display: 'flex' }}>
                  <Form.Item name={[f.name, 'header']} rules={required}><Input placeholder={t.header} style={{ width: 240 }} /></Form.Item>
                  <Form.Item name={[f.name, 'field']} rules={required}>
                    <Select style={{ width: 240 }} options={FIELDS.map((x) => ({ value: x, label: t.fields[x] }))} />
                  </Form.Item>
                  <MinusCircleOutlined onClick={() => remove(f.name)} aria-label={t.removeColumn} />
                </Space>
              ))}
              <Button type="dashed" icon={<PlusOutlined />} onClick={() => add({ header: '', field: 'Amount' })}>{t.addColumn}</Button>
            </>
          )}
        </Form.List>
        <Form.Item name="note" label={tx.shared.note} style={{ marginTop: 12 }}><Input.TextArea rows={2} /></Form.Item>
      </FormModal>
    </Card>
  );
}

function ExclusionTable({ rows }: { rows: Exclusion[] }) {
  const t = tx.pay.bank;
  if (rows.length === 0) return null;
  return (
    <Table<Exclusion> size="small" rowKey="employeeId" pagination={false} title={() => <b>{t.excluded(rows.length)}</b>} dataSource={rows} columns={[
      { title: t.employee, render: (_, e) => `${e.employeeCode} · ${e.employeeName}` },
      { title: t.amount, dataIndex: 'amount', align: 'right', width: 140, render: (v: number) => formatAmount(v) },
      { title: t.reason, dataIndex: 'reason' },
    ]} />
  );
}

/** Kết quả xuất tệp: các tệp (tải về), người không đưa vào tệp, đối chiếu tổng tiền (B6). */
function ExportResultView({ result }: { result: ExportResult }) {
  const t = tx.pay.bank;
  const { message } = App.useApp();
  return (
    <Space direction="vertical" style={{ width: '100%' }}>
      <Alert type="success" showIcon message={t.totals(formatAmount(result.batchTotal), formatAmount(result.fileTotal), formatAmount(result.excludedTotal))} />
      {result.files.map((f) => (
        <Space key={f.id}>
          <Button icon={<DownloadOutlined />} onClick={() => void downloadFile(`/api/v1/Payment_Batch_File/${f.id}/Content`, f.name).catch((e) => message.error(errorMessage(e)))}>
            {f.name}
          </Button>
          <Typography.Text type="secondary">{t.fileInfo(f.rowCount, formatAmount(f.totalAmount))}</Typography.Text>
        </Space>
      ))}
      <Typography.Text type="secondary" copyable={{ text: result.files.map((f) => `${f.name}: ${f.sha256}`).join('\n') }}>SHA-256</Typography.Text>
      <ExclusionTable rows={result.excluded} />
    </Space>
  );
}

/** Lệnh chi qua ngân hàng của lô: trạng thái, từng dòng, đối soát (chỉ hỏi ngân hàng, không gửi lại). */
function OrdersModal({ batch, open, onClose }: { batch: Batch; open: boolean; onClose: () => void }) {
  const t = tx.pay.bank;
  const key = ['paymentBatch', batch.id, 'orders'];
  const q = useQuery({ queryKey: key, enabled: open, queryFn: () => unwrap(api.GET('/api/v1/Payment_Batch/{id}/Bank_Transfers', { params: { path: { id: batch.id } } })) });
  const check = useApiMutation((o: Order) => unwrap(api.POST('/api/v1/Bank_Transfer_Order/{id}/Check', { params: { path: { id: o.id } } })),
    { invalidate: [key], success: t.checked });
  return (
    <Modal open={open} width={980} title={`${t.orders} · ${batch.number}`} footer={null} onCancel={onClose} destroyOnHidden>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
      {(q.data ?? []).length === 0 && !q.isLoading && <Typography.Text type="secondary">{t.noOrders}</Typography.Text>}
      <Space direction="vertical" style={{ width: '100%' }}>
        {(q.data ?? []).map((o) => (
          <Card key={o.id} size="small" title={<Space wrap><b>{o.bankName}</b><StatusTag status={o.status} /><Typography.Text type="secondary">{o.clientReference}</Typography.Text></Space>}
            extra={!['Completed', 'Rejected', 'Not_Received', 'Prepared'].includes(o.status) &&
              <Button size="small" onClick={() => check.mutate(o)} loading={check.isPending && check.variables?.id === o.id}>{t.check}</Button>}>
            <Space direction="vertical" style={{ width: '100%' }}>
              <Typography.Text>{t.orderInfo(o.lineCount, formatAmount(o.totalAmount), t.modes[o.connector] ?? o.connector)}</Typography.Text>
              {o.status === 'Pending_Bank_Approval' && <Alert type="info" showIcon message={t.pendingApproval} />}
              {o.status === 'Unknown' && <Alert type="warning" showIcon message={t.unknown} />}
              {o.message && <Typography.Text type="secondary">{o.message}</Typography.Text>}
              <Typography.Text type="secondary">{t.times(formatDateTime(o.sentAt), formatDateTime(o.checkedAt))}</Typography.Text>
              <Table<Schemas['BankTransferLineViewDto']> size="small" rowKey="id" pagination={false} dataSource={o.lines} columns={[
                { title: t.employee, render: (_, l) => `${l.employeeCode} · ${l.employeeName}` },
                { title: t.account, dataIndex: 'accountNumber', width: 110 },
                { title: t.amount, dataIndex: 'amount', align: 'right', width: 130, render: (v: number) => formatAmount(v) },
                { title: tx.common.status, dataIndex: 'status', width: 110, render: (s: string) => <StatusTag status={s} /> },
                { title: t.reason, dataIndex: 'failureReason' },
              ]} />
            </Space>
          </Card>
        ))}
      </Space>
    </Modal>
  );
}

/** Nút chi lương qua ngân hàng trên một lô chi (cột thao tác của bảng lô). */
export function BatchBankActions({ batch, invalidate }: { batch: Batch; invalidate: unknown[][] }) {
  const t = tx.pay.bank;
  const { can } = useAuth();
  const queryClient = useQueryClient();
  const open = batch.status === 'Requested';
  const canExport = can(P.bankFile.export);
  const canSend = can(P.bankTransfer.send);
  const canSee = canSend || can(P.paymentBatch.manage);
  const [exporting, setExporting] = useState(false);
  const [exported, setExported] = useState<ExportResult | null>(null);
  const [sending, setSending] = useState(false);
  const [sent, setSent] = useState<Order | null>(null);
  const [orders, setOrders] = useState(false);
  const templates = useQuery({ queryKey: ['bankFileTemplate'], enabled: exporting, queryFn: () => unwrap(api.GET('/api/v1/Bank_File_Template')) });
  const banks = useBanks(sending);
  const reconcile = useApiMutation(
    () => unwrap(api.POST('/api/v1/Payment_Batch/{id}/Reconcile_From_Bank', { params: { path: { id: batch.id } }, headers: ifMatch(batch.rowVersion) })),
    { invalidate: [...invalidate, ['paymentBatch', batch.id, 'orders']], success: t.reconciled },
  );
  return (
    <>
      {open && canExport && <Button size="small" onClick={() => setExporting(true)}>{t.exportFile}</Button>}
      {open && canSend && <Button size="small" onClick={() => setSending(true)}>{t.send}</Button>}
      {canSee && <Button size="small" onClick={() => setOrders(true)}>{t.orders}</Button>}
      {open && can(P.paymentBatch.manage) && (
        <ConfirmButton title={t.reconcileConfirm} onConfirm={() => reconcile.mutate()}>{t.reconcileFromBank}</ConfirmButton>
      )}
      <FormModal<{ templateId: string }> open={exporting} title={`${t.exportFile} · ${batch.number}`}
        extra={<Alert type="warning" showIcon style={{ marginBottom: 12 }} message={t.officialWarning} />}
        onSubmit={async (v) => {
          const result = await unwrap(api.POST('/api/v1/Payment_Batch/{id}/Bank_File', { params: { path: { id: batch.id } }, body: { templateId: v.templateId } }));
          setExported(result);
          return result;
        }}
        onClose={() => setExporting(false)}>
        <Form.Item name="templateId" label={t.template} rules={required}>
          <Select loading={templates.isLoading} options={(templates.data ?? []).filter((x) => x.isActive).map((x) => ({ value: x.id, label: `${x.bankName} · ${x.name}` }))} />
        </Form.Item>
      </FormModal>
      <Modal open={exported !== null} width={760} title={t.exported} footer={null} onCancel={() => setExported(null)} destroyOnHidden>
        {exported && <ExportResultView result={exported} />}
      </Modal>
      <FormModal<{ bankCode: string }> open={sending} title={`${t.send} · ${batch.number}`}
        extra={<Alert type="info" showIcon style={{ marginBottom: 12 }} message={t.sendHint} />}
        onSubmit={async (v) => {
          const order = await unwrap(api.POST('/api/v1/Payment_Batch/{id}/Bank_Transfer', { params: { path: { id: batch.id } }, body: { bankCode: v.bankCode } }));
          setSent(order);
          await queryClient.invalidateQueries({ queryKey: ['paymentBatch', batch.id, 'orders'] });
          return order;
        }}
        onClose={() => setSending(false)}>
        <Form.Item name="bankCode" label={t.bankName} rules={required}>
          <Select loading={banks.isLoading} options={(banks.data ?? []).map((b) => ({
            value: b.code, disabled: !b.canSubmit, label: b.canSubmit ? `${b.shortName} (${t.modes[b.connectionMode] ?? b.connectionMode})` : `${b.shortName} – ${b.problem ?? ''}`,
          }))} />
        </Form.Item>
      </FormModal>
      <Modal open={sent !== null} width={760} title={t.sent} footer={null} onCancel={() => setSent(null)} destroyOnHidden>
        {sent && (
          <Space direction="vertical" style={{ width: '100%' }}>
            <Alert type="success" showIcon message={t.orderInfo(sent.lineCount, formatAmount(sent.totalAmount), t.modes[sent.connector] ?? sent.connector)}
              description={t.sentHint} />
            <ExclusionTable rows={sent.excluded} />
          </Space>
        )}
      </Modal>
      <OrdersModal batch={batch} open={orders} onClose={() => setOrders(false)} />
    </>
  );
}
