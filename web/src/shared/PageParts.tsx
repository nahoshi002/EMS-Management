import { FileExcelOutlined, FilePdfOutlined, PlusOutlined, ReloadOutlined, SafetyCertificateOutlined } from '@ant-design/icons';
import { App, Button, Input, Popconfirm, Space } from 'antd';
import { useEffect, useRef, useState } from 'react';
import type { ReactNode } from 'react';
import { useSearchParams } from 'react-router-dom';
import { downloadFile, rawFetch, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { vi } from '@/i18n/vi';
import { SmartCaSignModal, useSigningAvailability } from '@/shared/SmartCaSign';
import { AdvancedSearch, type ListField } from './columnFilters';
import type { ClientListState } from './useClientList';
import type { ListState } from './useListState';

/** Thanh công cụ danh sách: tìm kiếm + bộ lọc + tải lại + thêm mới. */
export function ListToolbar({
  onSearch,
  searchPlaceholder,
  onReload,
  onCreate,
  createLabel,
  filters,
  exportType,
  exportParams,
  list,
  fields,
}: {
  onSearch?: (value: string) => void;
  /** Gợi ý riêng khi màn không tìm theo mã/tên (vd người trình, loại dữ liệu). */
  searchPlaceholder?: string;
  onReload: () => void;
  onCreate?: () => void;
  /** Nhãn riêng cho nút thêm (mặc định "Thêm mới"). */
  createLabel?: string;
  filters?: ReactNode;
  /** Loại dữ liệu xuất (/api/v1/Export/Types) – có thì hiện nút "Xuất Excel" theo bộ lọc hiện tại. */
  exportType?: string;
  exportParams?: Record<string, string | number | boolean | string[] | null | undefined>;
  /** Danh sách có lọc theo cột (ADR-0011): hiện nút Tìm nâng cao + bộ lọc đã lưu. Danh sách trả mảng dùng useClientList. */
  list?: ListState | ClientListState;
  fields?: ListField[] | null;
}) {
  // Danh sách lọc trên trình duyệt: trường lọc suy từ dữ liệu (đọc lúc render con, sau khi bảng đã gắn cột).
  const client = list && 'kind' in list ? list : undefined;
  const searchFields = fields ?? client?.clientFields();
  // Bộ lọc bên trái, nút thao tác bên phải (rà soát giao diện 2026-11-28) – CSS .ems-toolbar trong global.css.
  return (
    <div className="ems-toolbar">
      <div className="ems-toolbar-filters">
        {onSearch && (
          <Input.Search allowClear placeholder={searchPlaceholder ?? vi.common.searchPlaceholder} onSearch={onSearch} style={{ width: 260 }} />
        )}
        {filters}
        {list && searchFields && searchFields.length > 0 && (
          <AdvancedSearch fields={searchFields} filters={list.filters} setFilters={list.setFilters} labels={list.labels}
            scope={`${window.location.pathname}#${exportType ?? searchFields.map((f) => f.name).join(',')}`} />
        )}
      </div>
      <div className="ems-toolbar-actions">
        <Button icon={<ReloadOutlined />} onClick={onReload}>
          {vi.common.reload}
        </Button>
        {exportType && <ExportButton type={exportType} params={exportParams} clientFiltered={client?.active} />}
        {onCreate && (
          <Button type="primary" icon={<PlusOutlined />} onClick={onCreate}>
            {createLabel ?? vi.common.create}
          </Button>
        )}
      </div>
    </div>
  );
}

/** Nút thao tác cần xác nhận (kích hoạt, ngừng, trình duyệt…). */
export function ConfirmButton({
  title,
  onConfirm,
  children,
  danger,
  loading,
}: {
  title: string;
  onConfirm: () => void;
  children: ReactNode;
  danger?: boolean;
  loading?: boolean;
}) {
  return (
    <Popconfirm title={title} onConfirm={onConfirm} okText={vi.common.confirm} cancelText={vi.common.cancel}>
      <Button size="small" danger={danger} loading={loading}>
        {children}
      </Button>
    </Popconfirm>
  );
}

/**
 * Mở thẳng hồ sơ theo ?open=<id> rồi xóa tham số (gộp 2026-11-29 – mẫu useOpenParam + useEffect lặp ở nhiều trang).
 * Trả mã đang mở (null nếu không có).
 */
export function useOpenParamEffect(onOpen: (id: string) => void): string | null {
  const [id, clear] = useOpenParam();
  const handler = useRef(onOpen);
  handler.current = onOpen;
  useEffect(() => {
    if (!id) return;
    handler.current(id);
    clear();
  }, [id]); // chỉ chạy khi mã đổi; clear/onOpen đọc qua ref
  return id;
}

/** Tham số ?open=<id> (từ hộp việc duyệt) để mở thẳng hồ sơ. */
export function useOpenParam(): [string | null, () => void] {
  const [params, setParams] = useSearchParams();
  const id = params.get('open');
  const clear = () => {
    const next = new URLSearchParams(params);
    next.delete('open');
    setParams(next, { replace: true });
  };
  return [id, clear];
}
/**
 * Nút "Xuất Excel" (quyết định 2026-11-23): máy chủ tạo xlsx theo đúng bộ lọc đang áp dụng và phạm vi quyền của danh sách, ghi nhật ký xuất.
 * <paramref name="params"/> = tham số lọc của API danh sách (bỏ phân trang), kể cả Filter (lọc theo cột, ADR-0011).
 * <paramref name="clientFiltered"/> = danh sách lọc ngay trên trình duyệt (useClientList) đang có điều kiện: tệp xuất không áp được → báo.
 */
export function ExportButton({ type, params, label, clientFiltered }: {
  type: string; params?: Record<string, string | number | boolean | string[] | null | undefined>; label?: string; clientFiltered?: boolean;
}) {
  const [busy, setBusy] = useState(false);
  const { message } = App.useApp();
  const run = async () => {
    const query = new URLSearchParams({ Type: type, Format: 'xlsx' });
    for (const [k, v] of Object.entries(params ?? {})) {
      if (k === 'Page_Number' || k === 'Page_Size') continue;
      // Filter lặp được: máy chủ áp cùng điều kiện lọc cột như danh sách (ADR-0011).
      if (Array.isArray(v)) v.forEach((x) => query.append(k, x));
      else if (v !== undefined && v !== null && v !== '') query.set(k, String(v));
    }
    if (clientFiltered) message.warning(vi.listFilter.exportIgnoresColumns, 6);
    setBusy(true);
    try {
      await downloadFile(`/api/v1/Export?${query.toString()}`, `${type}.xlsx`);
    } catch (e) {
      message.error(errorMessage(e), 6);
    } finally {
      setBusy(false);
    }
  };
  return <Button icon={<FileExcelOutlined />} loading={busy} onClick={() => void run()}>{label ?? vi.common.exportExcel}</Button>;
}

/**
 * Nút tải báo cáo dạng Excel và PDF (quyết định 2026-11-23): gọi đúng API báo cáo với tham số đang xem + Format=xlsx|pdf. Máy chủ dựng tệp
 * (mỗi phần báo cáo một trang tính / một bảng PDF).
 */
export function ReportFileButtons({ path, params, name }: { path: string; params?: Record<string, string | number | boolean | string[] | null | undefined>; name: string }) {
  const [busy, setBusy] = useState<string | null>(null);
  const [signing, setSigning] = useState(false);
  const availability = useSigningAvailability();
  const { message } = App.useApp();
  const url = (format: 'xlsx' | 'pdf') => {
    const query = new URLSearchParams();
    for (const [k, v] of Object.entries(params ?? {})) {
      if (Array.isArray(v)) v.forEach((x) => query.append(k, x));
      else if (v !== undefined && v !== null && v !== '' && k !== 'Format' && k !== 'Section') query.set(k, String(v));
    }
    query.set('Format', format);
    return `${path}?${query.toString()}`;
  };
  // Ký số PDF (2026-11-28): lấy đúng báo cáo PDF đang xem rồi gửi máy chủ ký bằng chứng thư SmartCA của người tải.
  const startSigning = async (signerIdNumber: string): Promise<Schemas['SigningRequestInfo']> => {
    const pdf = await (await rawFetch(url('pdf'))).blob();
    const form = new FormData();
    form.set('file', pdf, `${name}.pdf`);
    form.set('signerIdNumber', signerIdNumber);
    form.set('description', name);
    return (await rawFetch('/api/v1/Signing_Request', { method: 'POST', body: form })).json();
  };
  const run = async (format: 'xlsx' | 'pdf') => {
    setBusy(format);
    try {
      await downloadFile(url(format), `${name}.${format}`);
    } catch (e) {
      message.error(errorMessage(e), 6);
    } finally {
      setBusy(null);
    }
  };
  return (
    <Space wrap>
      <Button icon={<FileExcelOutlined />} loading={busy === 'xlsx'} onClick={() => void run('xlsx')}>{vi.common.reportExcel}</Button>
      <Button icon={<FilePdfOutlined />} loading={busy === 'pdf'} onClick={() => void run('pdf')}>{vi.common.reportPdf}</Button>
      {availability.data?.enabled && (
        <Button icon={<SafetyCertificateOutlined />} onClick={() => setSigning(true)}>{vi.signing.signPdf}</Button>
      )}
      <SmartCaSignModal open={signing} subject={`${name}.pdf`} onClose={() => setSigning(false)} start={startSigning} downloadable />
    </Space>
  );
}
