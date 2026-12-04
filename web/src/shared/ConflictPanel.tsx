import { tx } from '@/i18n';
import { Alert, Button, Space, Table } from 'antd';

export interface CompareField<TValues> {
  name: keyof TValues & string;
  label: string;
  format?: (value: unknown) => string;
}

function show(field: { format?: (v: unknown) => string }, value: unknown): string {
  if (field.format) return field.format(value);
  if (value === null || value === undefined || value === '') return '—';
  if (typeof value === 'boolean') return value ? tx.common.yes : tx.common.no;
  if (typeof value === 'object' && 'format' in value && typeof (value as { format: unknown }).format === 'function') {
    return (value as { format: (f: string) => string }).format('DD/MM/YYYY');
  }
  if (Array.isArray(value)) return tx.errors.items(value.length);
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
      message={tx.errors.conflictTitle}
      description={
        <Space direction="vertical" style={{ width: '100%' }}>
          <span>{tx.errors.conflictBody}</span>
          <Table
            size="small"
            pagination={false}
            rowKey="name"
            dataSource={compare.map((f) => ({ name: f.name, label: f.label, server: show(f, server[f.name]), mine: show(f, mine[f.name]) }))}
            columns={[
              { title: tx.errors.field, dataIndex: 'label' },
              { title: tx.errors.serverValue, dataIndex: 'server' },
              { title: tx.errors.myValue, dataIndex: 'mine', render: (v: string, row) => (v !== row.server ? <strong>{v}</strong> : v) },
            ]}
          />
          <Space wrap>
            <Button danger onClick={onUseMine} loading={saving}>{tx.errors.conflictUseMine}</Button>
            <Button onClick={onUseServer}>{tx.errors.conflictUseServer}</Button>
          </Space>
        </Space>
      }
    />
  );
}
