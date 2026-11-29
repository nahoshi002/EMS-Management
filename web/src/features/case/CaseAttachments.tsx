import { UploadOutlined } from '@ant-design/icons';
import { useQueryClient } from '@tanstack/react-query';
import { App, Button, Select, Space, Tag, Upload } from 'antd';
import { useState } from 'react';
import { downloadFile, rawFetch, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { vi } from '@/i18n/vi';
import { formatDateTime } from '@/shared/dates';
import { ClientTable } from '@/shared/ClientTable';

/**
 * Tệp của hồ sơ (FR-CASE-001/005 – chốt 2026-11-14): bên xử lý chọn công khai/nội bộ; tệp người gửi (nhân viên tự gửi, khách hàng qua cổng) luôn công khai.
 * Tệp nội bộ chỉ hiện với người có quyền xem ghi chú nội bộ.
 */
export function CaseAttachmentsTab({ caseId, rows, canUpload, requester }: {
  caseId: string;
  rows: Schemas['CaseAttachmentDto'][];
  canUpload: boolean;
  requester: boolean;
}) {
  const queryClient = useQueryClient();
  const { message } = App.useApp();
  const [visibility, setVisibility] = useState<'Public' | 'Internal'>('Public');
  const [uploading, setUploading] = useState(false);

  const upload = async (file: File) => {
    setUploading(true);
    try {
      const form = new FormData();
      form.append('file', file);
      if (!requester) form.append('visibility', visibility);
      await rawFetch(`/api/v1/Case/${caseId}/Attachment`, { method: 'POST', body: form });
      await queryClient.invalidateQueries({ queryKey: ['case'] });
      message.success(vi.common.done);
    } catch (e) {
      message.error(errorMessage(e), 6);
    } finally {
      setUploading(false);
    }
  };

  return (
    <Space direction="vertical" style={{ width: '100%' }}>
      {canUpload && (
        <Space>
          {!requester && (
            <Select<'Public' | 'Internal'> value={visibility} onChange={setVisibility} style={{ width: 200 }} aria-label={vi.cs.visibility}
              options={[{ value: 'Public', label: vi.cs.visibilities.Public }, { value: 'Internal', label: vi.cs.visibilities.Internal }]} />
          )}
          <Upload showUploadList={false} beforeUpload={(f) => { void upload(f); return false; }}>
            <Button icon={<UploadOutlined />} loading={uploading}>{vi.cs.upload}</Button>
          </Upload>
        </Space>
      )}
      <ClientTable<Schemas['CaseAttachmentDto']>
        rowKey="id"
        size="small"
        dataSource={rows}
        locale={{ emptyText: vi.cs.noAttachments }}
        columns={[
          {
            title: vi.cs.attachments, dataIndex: 'fileName',
            render: (v: string, r) => <Button type="link" style={{ padding: 0 }} onClick={() => void downloadFile(`/api/v1/Case_Attachment/${r.id}/Download`, v)}>{v}</Button>,
          },
          { title: vi.cs.visibility, dataIndex: 'visibility', render: (v: string) => <Tag color={v === 'Internal' ? 'default' : 'blue'}>{vi.cs.visibilities[v] ?? v}</Tag> },
          { title: '', dataIndex: 'origin', render: (v: string) => vi.cs.origins[v] ?? v },
          { title: vi.common.createdAt, dataIndex: 'createdAt', render: (v: string) => formatDateTime(v) },
        ]}
      />
    </Space>
  );
}
