import { useQueryClient, type QueryKey } from '@tanstack/react-query';
import { Alert, App, Form, Input, Modal, type FormInstance } from 'antd';
import { useEffect, useState, type ReactNode } from 'react';
import { ApiError, errorMessage, toFormFieldErrors } from '@/api/problem';
import { vi } from '@/i18n/vi';
import { ConflictPanel, type CompareField } from './ConflictPanel';

/**
 * Sửa hồ sơ có phiên bản (If-Match): gặp 412 thì giữ nội dung đang nhập, tải bản mới nhất và cho so sánh – lưu đè (gửi Row_Version mới)
 * hoặc lấy bản mới vào biểu mẫu (BR-DATA-02, ui-gaps 2026-11-22). onSubmit nhận Row_Version cần gửi ở tham số thứ hai.
 */
export interface VersionedEdit<TValues> {
  rowVersion: string;
  reload: () => Promise<{ values: Partial<TValues>; rowVersion: string }>;
  compare: CompareField<TValues>[];
}

interface Props<TValues> {
  open: boolean;
  title: ReactNode;
  okText?: string;
  danger?: boolean;
  width?: number;
  initialValues?: Partial<TValues>;
  /** Gửi lên API; ném lỗi (ApiError) để hiện trong hộp thoại, lỗi trường gắn dưới ô nhập. Trả chuỗi = thông báo thành công riêng. */
  onSubmit: (values: TValues, rowVersion?: string) => Promise<unknown>;
  versioned?: VersionedEdit<TValues>;
  invalidate?: QueryKey[];
  success?: string;
  onClose: () => void;
  /** Nội dung phía trên biểu mẫu (giải thích, cảnh báo). */
  extra?: ReactNode;
  children: ReactNode | ((form: FormInstance<TValues>) => ReactNode);
}

/** Hộp thoại thao tác có biểu mẫu (lý do, kết quả, thêm dòng…): kiểm tra → gửi → làm mới → báo kết quả. */
export function FormModal<TValues extends object>(props: Props<TValues>) {
  const { open, title, okText, danger, width, initialValues, onSubmit, invalidate, success, onClose, extra, children, versioned } = props;
  const [form] = Form.useForm<TValues>();
  const queryClient = useQueryClient();
  const { message } = App.useApp();
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [rowVersion, setRowVersion] = useState<string | undefined>(versioned?.rowVersion);
  const [latest, setLatest] = useState<{ values: Partial<TValues>; rowVersion: string } | null>(null);
  useEffect(() => {
    if (!open) return;
    setRowVersion(versioned?.rowVersion);
    setLatest(null);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [open]);

  const submit = async (rowVersionOverride?: string) => {
    let values: TValues;
    try {
      values = await form.validateFields();
    } catch {
      return;
    }
    setSaving(true);
    setError(null);
    try {
      const result = await onSubmit(values, rowVersionOverride ?? rowVersion);
      await Promise.all((invalidate ?? []).map((queryKey) => queryClient.invalidateQueries({ queryKey })));
      message.success(typeof result === 'string' ? result : (success ?? vi.common.done));
      onClose();
    } catch (e) {
      if (e instanceof ApiError && e.isVersionConflict && versioned) {
        try {
          setLatest(await versioned.reload());
        } catch (reloadError) {
          setError(errorMessage(reloadError));
        }
        return;
      }
      const fieldErrors = toFormFieldErrors(e);
      if (fieldErrors.length > 0) form.setFields(fieldErrors as Parameters<typeof form.setFields>[0]);
      setError(errorMessage(e));
    } finally {
      setSaving(false);
    }
  };

  return (
    <Modal
      open={open}
      title={title}
      width={width ?? 560}
      okText={okText ?? vi.common.save}
      cancelText={vi.common.cancel}
      okButtonProps={{ danger, loading: saving, disabled: latest !== null }}
      onOk={() => void submit()}
      onCancel={onClose}
      destroyOnHidden
      maskClosable={false}
      afterOpenChange={(o) => !o && setError(null)}
    >
      {extra}
      {error && <Alert type="error" showIcon message={error} style={{ marginBottom: 16 }} />}
      {latest && versioned && (
        <ConflictPanel
          compare={versioned.compare}
          server={latest.values as Record<string, unknown>}
          mine={form.getFieldsValue(true) as Record<string, unknown>}
          saving={saving}
          onUseMine={() => {
            const next = latest.rowVersion;
            setRowVersion(next);
            setLatest(null);
            void submit(next);
          }}
          onUseServer={() => {
            form.setFieldsValue(latest.values as Parameters<typeof form.setFieldsValue>[0]);
            setRowVersion(latest.rowVersion);
            setLatest(null);
          }}
        />
      )}
      <Form form={form} layout="vertical" preserve={false} initialValues={initialValues as Parameters<typeof form.setFieldsValue>[0]}>
        {typeof children === 'function' ? children(form) : children}
      </Form>
    </Modal>
  );
}

/** Hộp thoại chỉ cần một lý do (chấm dứt, hủy, miễn, thu hồi…). */
export function ReasonModal({
  open,
  title,
  okText,
  danger = true,
  onSubmit,
  invalidate,
  onClose,
  extra,
}: {
  open: boolean;
  title: ReactNode;
  okText?: string;
  danger?: boolean;
  onSubmit: (reason: string) => Promise<unknown>;
  invalidate?: QueryKey[];
  onClose: () => void;
  extra?: ReactNode;
}) {
  return (
    <FormModal<{ reason: string }>
      open={open}
      title={title}
      okText={okText ?? vi.common.confirm}
      danger={danger}
      onSubmit={(v) => onSubmit(v.reason.trim())}
      invalidate={invalidate}
      onClose={onClose}
      extra={extra}
    >
      <Form.Item name="reason" label={vi.shared.reason} rules={[{ required: true, whitespace: true, message: vi.common.required }, { max: 1000 }]}>
        <Input.TextArea rows={3} />
      </Form.Item>
    </FormModal>
  );
}
