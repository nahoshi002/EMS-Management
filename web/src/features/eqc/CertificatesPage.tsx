import { DownloadOutlined } from '@ant-design/icons';
import { useQuery } from '@tanstack/react-query';
import { App, Button, Card, Select, Space } from 'antd';
import { useEffect, useState } from 'react';
import { api, downloadFile, unwrap } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { vi } from '@/i18n/vi';
import { filterOption, useEquipmentOptions } from '@/shared/lookups';
import { ListToolbar, ReportFileButtons, useOpenParam } from '@/shared/PageParts';
import { statusOptions } from '@/shared/StatusTag';
import { useListState } from '@/shared/useListState';
import { useUrlFilters, ViewFilterTag } from '@/shared/urlFilters';
import { CertificateDrawer } from './CertificateDrawer';
import { CertificateFormModal } from './CertificateForm';
import { CertificateTable } from './CertificatesTab';

type Kind = 'Inspection' | 'Calibration';
type Lifecycle = 'Draft' | 'Active' | 'Revoked';
type Verification = 'Pending' | 'Verified' | 'Needs_Info' | 'Rejected';

/** API-EQC-01, 06: danh sách giấy kiểm định/hiệu chuẩn và báo cáo. */
export function CertificatesPage() {
  const { can } = useAuth();
  const { message } = App.useApp();
  const list = useListState();
  const equipment = useEquipmentOptions();
  const [equipmentId, setEquipmentId] = useState<string>();
  const [kind, setKind] = useState<Kind>();
  const [lifecycle, setLifecycle] = useState<Lifecycle>();
  const [verification, setVerification] = useState<Verification>();
  const url = useUrlFilters();
  const [expiry, setExpiry] = useState(() => url.get('Expiry'));
  const [creating, setCreating] = useState(false);
  const [viewing, setViewing] = useState<string | null>(null);
  const [openId, clearOpen] = useOpenParam();

  useEffect(() => {
    if (!openId) return;
    setViewing(openId);
    clearOpen();
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [openId]);

  const q = useQuery({
    queryKey: ['certificate', 'list', list.query, equipmentId, kind, lifecycle, verification, expiry],
    queryFn: () =>
      unwrap(
        api.GET('/api/v1/Equipment_Certificate', {
          params: {
            query: {
              ...list.query,
              ...(equipmentId ? { Equipment_ID: equipmentId } : {}),
              ...(kind ? { Kind: kind } : {}),
              ...(lifecycle ? { Lifecycle_Status: lifecycle } : {}),
              ...(verification ? { Verification_Status: verification } : {}),
              ...(expiry ? { Expiry: expiry } : {}),
            },
          },
        }),
      ),
  });

  const report = async (section: 'Expiring' | 'Statuses' | 'Unconfigured') => {
    try {
      await downloadFile(`/api/v1/Equipment_Certificate/Report?Format=csv&Section=${section}`, `certificates-${section}.csv`);
    } catch (e) {
      message.error(errorMessage(e));
    }
  };

  return (
    <Card
      title={vi.eqc.title}
      extra={
        can(P.certificate.report) && (
          <Space>
            {(['Expiring', 'Statuses', 'Unconfigured'] as const).map((s) => (
              <Button key={s} size="small" icon={<DownloadOutlined />} onClick={() => void report(s)}>
                {vi.shared.downloadCsv} · {vi.shared.reportSections[s] ?? s}
              </Button>
            ))}
            <ReportFileButtons path="/api/v1/Equipment_Certificate/Report" name="bao-cao-giay-thiet-bi" />
          </Space>
        )
      }
    >
      <ViewFilterTag view={expiry} onClear={() => { setExpiry(undefined); url.clear('Expiry'); list.resetPage(); }} />
      <ListToolbar list={list} fields={q.data?.fields}
        onSearch={list.setSearch}
        onReload={() => void q.refetch()}
        exportType="Equipment_Certificate" exportParams={{ ...list.query, Equipment_ID: equipmentId, Kind: kind, Lifecycle_Status: lifecycle, Verification_Status: verification }}
        onCreate={can(P.certificate.create) ? () => setCreating(true) : undefined}
        filters={
          <>
            <Select allowClear showSearch filterOption={filterOption} placeholder={vi.eqc.equipment} style={{ width: 220 }} options={equipment.options}
              value={equipmentId} onChange={(v) => { setEquipmentId(v); list.resetPage(); }} />
            <Select allowClear placeholder={vi.eqc.kind} style={{ width: 140 }} value={kind}
              options={Object.entries(vi.eqc.kinds).map(([value, label]) => ({ value, label }))} onChange={(v) => { setKind(v as Kind); list.resetPage(); }} />
            <Select allowClear placeholder={vi.eqc.lifecycle} style={{ width: 150 }} value={lifecycle} options={statusOptions(['Draft', 'Active', 'Revoked'])}
              onChange={(v) => { setLifecycle(v); list.resetPage(); }} />
            <Select allowClear placeholder={vi.eqc.verification} style={{ width: 160 }} value={verification}
              options={statusOptions(['Pending', 'Verified', 'Needs_Info', 'Rejected'])} onChange={(v) => { setVerification(v); list.resetPage(); }} />
          </>
        }
      />
      <CertificateTable
        rows={q.data?.items ?? []}
        loading={q.isFetching}
        onOpen={setViewing}
        equipmentName={equipment.name}
        pagination={list.pagination(q.data)}
        decorate={(c) => list.columns(c, q.data)}
      />
      <CertificateFormModal open={creating} onClose={() => setCreating(false)} />
      <CertificateDrawer certificateId={viewing} onClose={() => setViewing(null)} />
    </Card>
  );
}
