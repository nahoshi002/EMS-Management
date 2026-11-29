import { Alert, Button, Space, Table } from 'antd';
import { vi } from '@/i18n/vi';

export interface CompareField<TValues> {
  name: keyof TValues & string;
  label: string;
  format?: (value: unknown) => string;
}

function show(field: { format?: (v: unknown) => string }, value: unknown): string {
  if (field.format) return field.format(value);
  if (value === null || value === undefined || value === '') return '—';
  if (typeof value === 'boolean') return value ? vi.common.yes : vi.common.no;
  if (typeof value === 'object' && 'format' in value && typeof (value as { format: unknown }).format === 'function') {
    return (value as { format: (f: string) => string }).format('DD/MM/YYYY');
  }
  if (Array.isArray(value)) return vi.errors.items(value.length);
  return String(value);
}

/**
 * Xung đột phiên bản (412, BR-DATA-02): bảng so sánh bản trên máy chủ với nội dung người dùng đang nhập, chọn lưu đè hoặc lấy bản mới.
 * Dùng chung cho EntityFormModal và FormModal (tùy chọn versioned).
 */
export function ConflictPanel<TValues>({ compare, server, mine, saving, onUseMine, onUseServer }: {
  compare: CompareField<TValues>[];
  server: Record<string, unknown>;
  mine: Record<string, unknown>;
  saving?: boolean;
  onUseMine: () => void;
  onUseServer: () => void;
}) {
  return (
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
            dataSource={compare.map((f) => ({ name: f.name, label: f.label, server: show(f, server[f.name]), mine: show(f, mine[f.name]) }))}
            columns={[
              { title: vi.errors.field, dataIndex: 'label' },
              { title: vi.errors.serverValue, dataIndex: 'server' },
              { title: vi.errors.myValue, dataIndex: 'mine', render: (v: string, row) => (v !== row.server ? <strong>{v}</strong> : v) },
            ]}
          />
          <Space wrap>
            <Button danger onClick={onUseMine} loading={saving}>{vi.errors.conflictUseMine}</Button>
            <Button onClick={onUseServer}>{vi.errors.conflictUseServer}</Button>
          </Space>
        </Space>
      }
    />
  );
}
