import { useQuery } from '@tanstack/react-query';
import { Button, Table } from 'antd';
import { useState } from 'react';
import { api, unwrap } from '@/api/client';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { StatusTag } from '@/shared/StatusTag';
import { CertificateDrawer, validity } from './CertificateDrawer';
import { CertificateFormModal, type Certificate } from './CertificateForm';
import type { ColumnsType } from 'antd/es/table';
import { tx } from '@/i18n';

/** Giấy kiểm định/hiệu chuẩn của một thiết bị (trong chi tiết thiết bị). */
export function CertificatesTab({ equipmentId }: { equipmentId: string }) {
  const { can } = useAuth();
  const [creating, setCreating] = useState(false);
  const [viewing, setViewing] = useState<string | null>(null);
  const q = useQuery({
    queryKey: ['certificate', 'byEquipment', equipmentId],
    queryFn: () => unwrap(api.GET('/api/v1/Equipment_Certificate', { params: { query: { Equipment_ID: equipmentId, Page_Size: 100 } } })),
  });
  return (
    <>
      {can(P.certificate.create) && (
        <Button type="primary" style={{ marginBottom: 12 }} onClick={() => setCreating(true)}>
          {tx.common.create}
        </Button>
      )}
      <CertificateTable rows={q.data?.items ?? []} loading={q.isFetching} onOpen={setViewing} />
      <CertificateFormModal open={creating} defaults={{ equipmentId }} onClose={() => setCreating(false)} />
      <CertificateDrawer certificateId={viewing} onClose={() => setViewing(null)} />
    </>
  );
}

export function CertificateTable({
  rows,
  loading,
  onOpen,
  equipmentName,
  pagination,
  decorate,
}: {
  rows: Certificate[];
  loading: boolean;
  onOpen: (id: string) => void;
  equipmentName?: (id: string) => string;
  pagination?: false | object;
  /** Gắn ô lọc trên cột (danh sách chính – ADR-0011). */
  decorate?: (cols: ColumnsType<Certificate>) => ColumnsType<Certificate>;
}) {
  return (
    <Table<Certificate>
      rowKey="id"
      size="small"
      loading={loading}
      dataSource={rows}
      pagination={pagination ?? false}
      scroll={{ x: 900 }}
      columns={(decorate ?? ((c: ColumnsType<Certificate>) => c))([
        ...(equipmentName ? [{ title: tx.eqc.equipment, dataIndex: 'equipmentId', render: (id: string) => equipmentName(id) }] : []),
        { title: tx.eqc.kind, dataIndex: 'kind', width: 110, render: (k: string) => tx.eqc.kinds[k] ?? k },
        { title: tx.shared.number, dataIndex: 'number', width: 130 },
        { title: tx.shared.validFrom, render: (_: unknown, c: Certificate) => validity(c) },
        { title: tx.eqc.verification, dataIndex: 'verificationStatus', width: 130, render: (s: string) => <StatusTag status={s} /> },
        { title: tx.eqc.acceptance, dataIndex: 'acceptanceResult', width: 140, render: (s: string) => <StatusTag status={s} /> },
        { title: tx.eqc.lifecycle, dataIndex: 'lifecycleStatus', width: 120, render: (s: string) => <StatusTag status={s} /> },
        {
          title: '',
          width: 90,
          render: (_: unknown, c: Certificate) => (
            <Button size="small" onClick={() => onOpen(c.id)}>
              {tx.common.detail}
            </Button>
          ),
        },
      ])}
    />
  );
}
