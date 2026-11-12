import { useQueryClient, type QueryKey } from '@tanstack/react-query';
import { Alert, App, Button, Form, Modal, Space, Table, type FormInstance } from 'antd';
import { useEffect, useMemo, useState, type ReactNode } from 'react';
import { ApiError, errorMessage, toFormFieldErrors } from '@/api/problem';
import { vi } from '@/i18n/vi';

export interface Versioned {
  id: string;
  rowVersion: string;
}

export interface CompareField<TValues> {
  name: keyof TValues & string;
  label: string;
  format?: (value: unknown) => string;
}

interface Props<TEntity extends Versioned, TValues extends object> {
  open: boolean;
  title: string;
  /** Bản ghi đang sửa; null/undefined = thêm mới. */
  entity?: TEntity | null;
  /** Giá trị khởi tạo khi thêm mới. */
  defaults?: Partial<TValues>;
  toValues: (entity: TEntity) => TValues;
  create: (values: TValues) => Promise<unknown>;
  update: (entity: TEntity, values: TValues, rowVersion: string) => Promise<unknown>;
  /** Tải bản mới nhất khi gặp 412 để so sánh (giữ nguyên nội dung người dùng đã nhập). */
  reload: (id: string) => Promise<TEntity>;
  compare: CompareField<TValues>[];
  invalidate: QueryKey[];
  onClose: () => void;
  children: (form: FormInstance<TValues>) => ReactNode;
  width?: number;
}

function show(field: { format?: (v: unknown) => string }, value: unknown): string {
  if (field.format) return field.format(value);
  if (value === null || value === undefined || value === '') return '—';
  if (typeof value === 'boolean') return value ? vi.common.yes : vi.common.no;
  if (typeof value === 'object' && 'format' in value && typeof (value as { format: unknown }).format === 'function') {
    return (value as { format: (f: string) => string }).format('DD/MM/YYYY');
  }
  return String(value);
}

/**
 * Biểu mẫu thêm/sửa dùng chung. Sửa luôn gửi If-Match = Row_Version của bản đang mở; gặp 412 thì giữ nguyên bản nháp
 * của người dùng, tải bản mới nhất và cho chọn lưu đè hoặc lấy bản mới (frontend-react.instructions.md, BR-DATA-02).
 */
export function EntityFormModal<TEntity extends Versioned, TValues extends object>(props: Props<TEntity, TValues>) {
  const { open, title, entity, defaults, toValues, create, update, reload, compare, invalidate, onClose, children, width } = props;
  const [form] = Form.useForm<TValues>();
  const queryClient = useQueryClient();
  const { message } = App.useApp();
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [latest, setLatest] = useState<TEntity | null>(null);
  const [base, setBase] = useState<TEntity | null>(null);

  // Giá trị ban đầu truyền qua initialValues: Form nằm trong Modal (destroyOnHidden) chỉ được gắn sau khi mở,
  // nên không thể setFieldsValue trong effect lúc mở.
  // eslint-disable-next-line react-hooks/exhaustive-deps
  const initialValues = useMemo(() => (entity ? toValues(entity) : (defaults ?? {})), [open, entity]);

  useEffect(() => {
    if (!open) return;
    setError(null);
    setLatest(null);
    setBase(entity ?? null);
  }, [open, entity]);

  const save = async (rowVersionOverride?: string) => {
    let values: TValues;
    try {
      values = await form.validateFields();
    } catch {
      return;
    }
    setSaving(true);
    setError(null);
    try {
      if (base) await update(base, values, rowVersionOverride ?? base.rowVersion);
      else await create(values);
      await Promise.all(invalidate.map((queryKey) => queryClient.invalidateQueries({ queryKey })));
      message.success(vi.common.saved);
      onClose();
    } catch (e) {
      if (e instanceof ApiError && e.isVersionConflict && base) {
        try {
          setLatest(await reload(base.id));
        } catch (reloadError) {
          setError(errorMessage(reloadError));
        }
      } else {
        const fieldErrors = toFormFieldErrors(e);
        if (fieldErrors.length > 0) form.setFields(fieldErrors as Parameters<typeof form.setFields>[0]);
        setError(errorMessage(e));
      }
    } finally {
      setSaving(false);
    }
  };

  const overwrite = () => {
    if (!latest) return;
    setBase(latest);
    const version = latest.rowVersion;
    setLatest(null);
    void save(version);
  };

  const takeServer = () => {
    if (!latest) return;
    form.setFieldsValue(toValues(latest) as Parameters<typeof form.setFieldsValue>[0]);
    setBase(latest);
    setLatest(null);
  };

  // Chỉ đọc giá trị biểu mẫu khi đang có xung đột (lúc đó Form chắc chắn đã gắn trong Modal).
  const server = latest ? (toValues(latest) as Record<string, unknown>) : null;
  const mine = server ? (form.getFieldsValue(true) as Record<string, unknown>) : {};

  return (
    <Modal
      open={open}
      title={title}
      width={width ?? 640}
      onCancel={onClose}
      destroyOnHidden
      maskClosable={false}
      footer={[
        <Button key="cancel" onClick={onClose}>
          {vi.common.cancel}
        </Button>,
        <Button key="save" type="primary" loading={saving} disabled={latest !== null} onClick={() => void save()}>
          {vi.common.save}
        </Button>,
      ]}
    >
      {error && <Alert type="error" showIcon message={error} style={{ marginBottom: 16 }} />}
      {latest && server && (
        <Alert
          type="warning"
          showIcon
          style={{ marginBottom: 16 }}
          message={vi.errors.conflictTitle}
          description={
            <Space direction="vertical" style={{ width: '100%' }}>
              <span>{vi.errors.conflictBody}</span>
              <Table
                size="small"
                pagination={false}
                rowKey="name"
                dataSource={compare.map((f) => ({
                  name: f.name,
                  label: f.label,
                  server: show(f, server[f.name]),
                  mine: show(f, mine[f.name]),
                }))}
                columns={[
                  { title: vi.errors.field, dataIndex: 'label' },
                  { title: vi.errors.serverValue, dataIndex: 'server' },
                  {
                    title: vi.errors.myValue,
                    dataIndex: 'mine',
                    render: (v: string, row) => (v !== row.server ? <strong>{v}</strong> : v),
                  },
                ]}
              />
              <Space wrap>
                <Button danger onClick={overwrite} loading={saving}>
                  {vi.errors.conflictUseMine}
                </Button>
                <Button onClick={takeServer}>{vi.errors.conflictUseServer}</Button>
              </Space>
            </Space>
          }
        />
      )}
      <Form form={form} layout="vertical" preserve={false} initialValues={initialValues as Parameters<typeof form.setFieldsValue>[0]}>
        {children(form)}
      </Form>
    </Modal>
  );
}
