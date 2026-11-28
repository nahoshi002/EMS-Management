import { DownloadOutlined, ReloadOutlined } from '@ant-design/icons';
import { useQuery } from '@tanstack/react-query';
import { Alert, App, Button, Card, Table, Typography } from 'antd';
import { api, downloadFile, unwrap } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { vi } from '@/i18n/vi';
import { formatDateTime } from '@/shared/dates';
import { SigningStatusTag, type SigningInfo } from '@/shared/SmartCaSign';

const t = vi.signing;

/** Ký số của tôi (2026-11-28): các lượt ký số VNPT SmartCA tôi đã yêu cầu; tải lại bản đã ký. */
export function MySigningPage() {
  const { message } = App.useApp();
  const q = useQuery({
    queryKey: ['signing', 'mine'],
    queryFn: () => unwrap(api.GET('/api/v1/Signing_Request')),
    refetchInterval: (query) => (query.state.data?.some((r) => r.status === 'Pending' || r.status === 'Waiting_Confirm') ? 5000 : false),
  });
  const download = async (r: SigningInfo) => {
    try {
      await downloadFile(`/api/v1/Signing_Request/${r.id}/File`, r.fileName);
    } catch (e) {
      message.error(errorMessage(e), 6);
    }
  };
  return (
    <Card title={t.mine}>
      <Typography.Paragraph type="secondary">{t.mineHint}</Typography.Paragraph>
      <div className="ems-toolbar">
        <div className="ems-toolbar-filters" />
        <div className="ems-toolbar-actions">
          <Button icon={<ReloadOutlined />} onClick={() => void q.refetch()}>{vi.common.reload}</Button>
        </div>
      </div>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} style={{ marginBottom: 12 }} />}
      <Table<SigningInfo>
        rowKey="id"
        loading={q.isFetching && !q.data}
        dataSource={q.data ?? []}
        pagination={{ pageSize: 20, hideOnSinglePage: true }}
        scroll={{ x: 1100 }}
        columns={[
          { title: vi.common.createdAt, dataIndex: 'createdAt', width: 150, render: formatDateTime },
          { title: t.source, dataIndex: 'sourceType', width: 120, render: (s: string) => t.sources[s] ?? s },
          { title: t.file, dataIndex: 'fileName', width: 260, ellipsis: true },
          { title: t.code, dataIndex: 'displayCode', width: 130 },
          { title: vi.common.status, dataIndex: 'status', width: 190, render: (_, r) => <SigningStatusTag info={r} /> },
          { title: t.signedBy, dataIndex: 'signerName', width: 200, ellipsis: true },
          { title: vi.shared.note, dataIndex: 'error', ellipsis: true, render: (e?: string | null) => e && <Typography.Text type="danger">{e}</Typography.Text> },
          {
            title: '',
            width: 150,
            render: (_, r) => r.status === 'Signed' && (
              <Button size="small" icon={<DownloadOutlined />} onClick={() => void download(r)}>{t.download}</Button>
            ),
          },
        ]}
      />
    </Card>
  );
}
