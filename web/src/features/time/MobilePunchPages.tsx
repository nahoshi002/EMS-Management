import { useQuery } from '@tanstack/react-query';
import { Alert, Button, Card, Checkbox, DatePicker, Form, Input, InputNumber, Modal, Select, Space, Tabs, Tag, Typography } from "antd";
import type { Dayjs } from 'dayjs';
import { useState } from 'react';
import { api, ifMatch, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { dayjs, formatDateTime, toDateOnly } from '@/shared/dates';
import { FormModal, ReasonModal } from '@/shared/FormModal';
import { GoogleMap, useMapConfig } from "@/shared/GoogleMap";
import { useDepartmentOptions } from '@/shared/lookups';
import { ConfirmButton } from '@/shared/PageParts';
import { EmployeeSelect } from '@/shared/pickers';
import { useApiMutation } from '@/shared/useApiMutation';
import { ClientTable } from '@/shared/ClientTable';
import { required } from '@/shared/forms';
import { tx } from '@/i18n';
import { AuthImageModal } from './FacePages';

type Zone = Schemas['AttendanceGeofenceDto'];
type Punch = Schemas['MobilePunchViewDto'];
const t = tx.time.mobile;
// Google Maps (quyết định 2026-11-23): liên kết mở Google Maps không cần API key; bản đồ nhúng dùng key ở Cấu hình hệ thống.
const mapUrl = (lat: number, lon: number) => `https://www.google.com/maps?q=${lat},${lon}`;

/** Vùng chấm công bằng điện thoại (KT-05 / GĐ 7, chốt 2026-11-14): nhiều vùng, mỗi vùng toạ độ tâm + bán kính (mặc định 200 m). */
export function GeofencesPage() {
  const { can } = useAuth();
  const manage = can(P.geofence.manage);
  const departments = useDepartmentOptions();
  const [showInactive, setShowInactive] = useState(false);
  const [editing, setEditing] = useState<Zone | 'new' | null>(null);
  const q = useQuery({
    queryKey: ['geofences', showInactive],
    queryFn: () => unwrap(api.GET('/api/v1/Attendance_Geofence', { params: { query: { Include_Inactive: showInactive } } })),
  });
  const toggle = useApiMutation(
    (z: Zone) => unwrap(z.status === 'Active'
      ? api.POST('/api/v1/Attendance_Geofence/{id}/Deactivate', { params: { path: { id: z.id } }, headers: ifMatch(z.rowVersion) })
      : api.POST('/api/v1/Attendance_Geofence/{id}/Activate', { params: { path: { id: z.id } }, headers: ifMatch(z.rowVersion) })),
    { invalidate: [['geofences']] },
  );
  const current = editing && editing !== 'new' ? editing : null;

  return (
    <Card title={t.geofences}>
      <Space direction="vertical" style={{ width: '100%' }}>
        <Alert type="info" showIcon message={t.geofenceHint} />
        {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
        <GoogleMap height={300} circles={(q.data ?? []).filter((z) => z.status === "Active").map((z) => ({ key: z.id, name: `${z.code} – ${z.name}`, latitude: z.latitude, longitude: z.longitude, radiusMeters: z.radiusMeters }))} />
        <ClientTable<Zone>
          toolbar="full"
          onReload={() => void q.refetch()}
          onCreate={manage ? () => setEditing('new') : undefined} createLabel={t.addGeofence}
          exportType="Attendance_Geofence" exportParams={{ Include_Inactive: showInactive }}
          filters={<Checkbox checked={showInactive} onChange={(e) => setShowInactive(e.target.checked)}>{t.showInactive}</Checkbox>}
          rowKey="id"
          size="small"
          loading={q.isFetching}
          dataSource={q.data ?? []}
          columns={[
            { title: t.code, dataIndex: 'code', render: (v: string) => <Typography.Text code>{v}</Typography.Text> },
            { title: t.name, render: (_, z) => <>{z.name}<div style={{ color: 'var(--ems-text-secondary)', fontSize: 12 }}>{z.departmentId ? departments.name(z.departmentId) : ''}</div></> },
            {
              title: `${t.latitude}, ${t.longitude}`,
              render: (_, z) => <a href={mapUrl(z.latitude, z.longitude)} target="_blank" rel="noreferrer">{z.latitude}, {z.longitude}</a>,
            },
            { title: t.radius, dataIndex: 'radiusMeters', render: (v: number) => t.meters(v) },
            { title: t.status, dataIndex: 'status', render: (v: string) => <Tag color={v === 'Active' ? 'green' : undefined}>{t.statuses[v] ?? v}</Tag> },
            {
              title: '',
              render: (_, z) => manage && (
                <Space>
                  <Button size="small" onClick={() => setEditing(z)}>{tx.common.edit}</Button>
                  <ConfirmButton title={`${z.status === 'Active' ? tx.common.deactivate : tx.common.activate}?`} onConfirm={() => toggle.mutate(z)}>
                    {z.status === 'Active' ? tx.common.deactivate : tx.common.activate}
                  </ConfirmButton>
                </Space>
              ),
            },
          ]}
        />
      </Space>
      <FormModal<Schemas["SaveGeofenceRequest"]>
        open={editing !== null}
        width={760}
        title={current ? `${tx.common.edit} · ${current.code}` : t.addGeofence}
        initialValues={current
          ? { code: current.code, name: current.name, latitude: current.latitude, longitude: current.longitude, radiusMeters: current.radiusMeters, departmentId: current.departmentId }
          : { radiusMeters: 200 }}
        versioned={current ? {
          rowVersion: current.rowVersion,
          reload: async () => {
            const x = (await unwrap(api.GET('/api/v1/Attendance_Geofence', { params: { query: { Include_Inactive: true } } }))).find((y) => y.id === current.id);
            if (!x) throw new Error(tx.common.notFound);
            return { values: { code: x.code, name: x.name, latitude: x.latitude, longitude: x.longitude, radiusMeters: x.radiusMeters, departmentId: x.departmentId }, rowVersion: x.rowVersion };
          },
          compare: [
            { name: 'name', label: t.name },
            { name: 'latitude', label: t.latitude },
            { name: 'longitude', label: t.longitude },
            { name: 'radiusMeters', label: t.radius },
            { name: 'departmentId', label: t.department, format: (v) => departments.name(v as string | null) || '—' },
          ],
        } : undefined}
        onSubmit={(v, rv) => {
          const body = { ...v, radiusMeters: v.radiusMeters ?? null, departmentId: v.departmentId ?? null };
          return current
            ? unwrap(api.PATCH('/api/v1/Attendance_Geofence/{id}', { params: { path: { id: current.id } }, body, headers: ifMatch(rv ?? current.rowVersion) }))
            : unwrap(api.POST('/api/v1/Attendance_Geofence', { body }));
        }}
        invalidate={[['geofences']]}
        onClose={() => setEditing(null)}
      >
        <Form.Item name="code" label={t.code} rules={required}><Input disabled={!!current} maxLength={50} /></Form.Item>
        <Form.Item name="name" label={t.name} rules={required}><Input maxLength={200} /></Form.Item>
        <Space>
          <Form.Item name="latitude" label={t.latitude} rules={required}><InputNumber min={-90} max={90} step={0.000001} precision={6} style={{ width: 160 }} /></Form.Item>
          <Form.Item name="longitude" label={t.longitude} rules={required}><InputNumber min={-180} max={180} step={0.000001} precision={6} style={{ width: 160 }} /></Form.Item>
        </Space>
        <Form.Item name="radiusMeters" label={t.radius} extra={t.radiusHint}><InputNumber min={10} max={5000} /></Form.Item>
        <Form.Item name="departmentId" label={t.department}><Select allowClear showSearch optionFilterProp="label" options={departments.options} /></Form.Item>
        <GeofenceMapField others={(q.data ?? []).filter((z) => z.status === "Active" && z.id !== current?.id)} />
      </FormModal>
    </Card>
  );
}

/** Lượt chấm công bằng điện thoại trong phạm vi; duyệt lượt ngoài vùng / vị trí giả / không vị trí (người chấm không tự duyệt – BR-WF-01). */
export function MobilePunchesPage() {
  return (
    <Card title={t.punches}>
      <Tabs items={[
        { key: 'pending', label: t.pendingTab, children: <PunchList pendingOnly /> },
        { key: 'all', label: t.allTab, children: <PunchList pendingOnly={false} /> },
      ]} />
    </Card>
  );
}

function PunchList({ pendingOnly }: { pendingOnly: boolean }) {
  const { can } = useAuth();
  const [range, setRange] = useState<[Dayjs, Dayjs]>([dayjs().subtract(6, 'day'), dayjs()]);
  const [employeeId, setEmployeeId] = useState<string | undefined>();
  const [rejecting, setRejecting] = useState<Punch | null>(null);
  const [viewing, setViewing] = useState<Punch | null>(null);
  const [selfie, setSelfie] = useState<Punch | null>(null);
  const zones = useQuery({ queryKey: ["geofences", false], enabled: can(P.geofence.read),
    queryFn: () => unwrap(api.GET("/api/v1/Attendance_Geofence", { params: { query: { Include_Inactive: false } } })) });
  const mapKey = useMapConfig().data?.googleApiKey;
  const q = useQuery({
    queryKey: ["mobilePunches", pendingOnly, pendingOnly ? null : range.map((d) => toDateOnly(d)), employeeId],
    queryFn: () => unwrap(api.GET('/api/v1/Mobile_Punch', {
      params: { query: { Pending_Only: pendingOnly, From: pendingOnly ? undefined : toDateOnly(range[0]) ?? undefined, To: pendingOnly ? undefined : toDateOnly(range[1]) ?? undefined, Employee_ID: employeeId } },
    })),
  });
  const approve = useApiMutation(
    (p: Punch) => unwrap(api.POST('/api/v1/Mobile_Punch/{id}/Approve', { params: { path: { id: p.punch.id } }, body: { note: null }, headers: ifMatch(p.punch.rowVersion) })),
    { invalidate: [['mobilePunches']], success: t.approved },
  );

  return (
    <Space direction="vertical" style={{ width: '100%' }}>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
      <ClientTable<Punch>
        toolbar="full"
        onReload={() => void q.refetch()}
        exportType="Mobile_Punch"
        exportParams={{
          Pending_Only: pendingOnly, From: pendingOnly ? undefined : toDateOnly(range[0]), To: pendingOnly ? undefined : toDateOnly(range[1]), Employee_ID: employeeId,
        }}
        filters={(
          <>
            {!pendingOnly && (
              <DatePicker.RangePicker value={range} format="DD/MM/YYYY" allowClear={false} onChange={(v) => v?.[0] && v[1] && setRange([v[0], v[1]])} />
            )}
            <div style={{ width: 280 }}><EmployeeSelect value={employeeId ?? null} onChange={(v) => setEmployeeId(v ?? undefined)} /></div>
          </>
        )}
        rowKey={(r) => r.punch.id}
        size="small"
        loading={q.isFetching}
        dataSource={q.data ?? []}
        pageSize={50}
        columns={[
          { title: t.occurredAt, render: (_, r) => formatDateTime(r.punch.occurredAt) },
          { title: t.employee, render: (_, r) => `${r.employeeCode} – ${r.employeeName}` },
          {
            title: t.zone,
            render: (_, r) => (
              <>
                {r.geofenceName ?? '—'}
                {r.punch.distanceMeters != null && <div style={{ color: 'var(--ems-text-secondary)', fontSize: 12 }}>{t.distance}: {t.meters(r.punch.distanceMeters)}</div>}
              </>
            ),
          },
          {
            title: t.accuracy,
            render: (_, r) => (
              <>
                {r.punch.accuracyMeters != null ? `±${t.meters(r.punch.accuracyMeters)}` : '—'}
                {r.punch.latitude != null && r.punch.longitude != null && (
                  <div><a href={mapUrl(r.punch.latitude, r.punch.longitude)} target="_blank" rel="noreferrer">{t.map}</a>{mapKey && <> · <a onClick={() => setViewing(r)}>{tx.maps.view}</a></>}</div>
                )}
              </>
            ),
          },
          {
            // Nhiều lý do ghép bằng dấu phẩy (vd ngoài vùng + không khớp mặt – 2026-12-06).
            title: t.reason,
            render: (_, r) => (r.punch.reviewReason ?? '').split(',').filter(Boolean).map((x) => <Tag key={x} color="orange">{t.reasons[x] ?? x}</Tag>),
          },
          {
            title: t.face,
            render: (_, r) => r.face && (
              <Space direction="vertical" size={2}>
                <Tag color={r.face.result === 'Matched' ? 'green' : 'red'}>{t.faceResults[r.face.result] ?? r.face.result}</Tag>
                {r.face.score != null && <span style={{ fontSize: 12, color: 'var(--ems-text-secondary)' }}>{t.score(`${Math.round(r.face.score * 100)}%`)}</span>}
                {r.face.hasSelfie && can(P.face.viewSelfie) && <a onClick={() => setSelfie(r)}>{t.viewSelfie}</a>}
              </Space>
            ),
          },
          {
            title: t.status,
            render: (_, r) => (
              <Tag color={r.punch.status === 'Accepted' ? 'green' : r.punch.status === 'Rejected' ? 'red' : 'gold'}>{t.punchStatuses[r.punch.status] ?? r.punch.status}</Tag>
            ),
          },
          { title: t.device, render: (_, r) => <span style={{ fontSize: 12 }}>{r.punch.deviceInfo ?? ''}</span> },
          ...(pendingOnly ? [] : [{ title: t.reviewed, render: (_: unknown, r: Punch) => <span style={{ fontSize: 12 }}>{r.punch.reviewNote ?? ''}</span> }]),
          {
            title: '',
            render: (_, r) => r.punch.status === 'Pending_Review' && (
              <Space>
                <ConfirmButton title={`${t.approve}?`} onConfirm={() => approve.mutate(r)}>{t.approve}</ConfirmButton>
                <Button size="small" danger onClick={() => setRejecting(r)}>{t.reject}</Button>
              </Space>
            ),
          },
        ]}
      />
      <Modal open={viewing !== null} width={720} footer={null} onCancel={() => setViewing(null)} destroyOnHidden
        title={viewing ? `${viewing.employeeCode} · ${formatDateTime(viewing.punch.occurredAt)}` : ""}>
        {viewing?.punch.latitude != null && viewing.punch.longitude != null && (
          <GoogleMap height={380}
            circles={(zones.data ?? []).map((z) => ({ key: z.id, name: z.name, latitude: z.latitude, longitude: z.longitude, radiusMeters: z.radiusMeters }))}
            points={[{ key: viewing.punch.id, latitude: viewing.punch.latitude, longitude: viewing.punch.longitude, title: tx.maps.punchPoint }]} />
        )}
      </Modal>
      <AuthImageModal path={selfie ? `/api/v1/Mobile_Punch/${selfie.punch.id}/Selfie` : null}
        title={selfie ? t.selfieTitle(`${selfie.employeeCode} · ${formatDateTime(selfie.punch.occurredAt)}`) : ""} note={t.selfieAudit} onClose={() => setSelfie(null)} />
      <ReasonModal
        open={rejecting !== null}
        title={rejecting ? `${t.reject} · ${rejecting.employeeCode} · ${formatDateTime(rejecting.punch.occurredAt)}` : ''}
        okText={t.reject}
        onSubmit={(note) => unwrap(api.POST('/api/v1/Mobile_Punch/{id}/Reject', {
          params: { path: { id: rejecting!.punch.id } }, body: { note }, headers: ifMatch(rejecting!.punch.rowVersion),
        }))}
        invalidate={[['mobilePunches']]}
        onClose={() => setRejecting(null)}
      />
    </Space>
  );
}

/**
 * Chọn vùng trên Google Maps (quyết định 2026-11-23): nhấp để đặt tâm, kéo hình tròn / mép để đổi vị trí, bán kính – đồng bộ hai chiều với ô vĩ độ, kinh
 * độ, bán kính trong form. Hiện các vùng khác để tránh chồng lấn.
 */
function GeofenceMapField({ others }: { others: Zone[] }) {
  const form = Form.useFormInstance();
  const latitude = Form.useWatch('latitude', form) as number | undefined;
  const longitude = Form.useWatch('longitude', form) as number | undefined;
  const radius = (Form.useWatch('radiusMeters', form) as number | undefined) ?? 200;
  const config = useMapConfig();
  if (!config.data?.googleApiKey) return null;
  const has = typeof latitude === 'number' && typeof longitude === 'number';
  return (
    <Form.Item label={tx.maps.title} extra={tx.maps.pickHint}>
      <GoogleMap height={320}
        circles={others.map((z) => ({ key: z.id, name: z.name, latitude: z.latitude, longitude: z.longitude, radiusMeters: z.radiusMeters, color: 'var(--ems-text-secondary)' }))}
        editable={has ? { key: 'edit', name: '', latitude: latitude!, longitude: longitude!, radiusMeters: radius } : null}
        onEdit={(v) => form.setFieldsValue({ latitude: v.latitude, longitude: v.longitude, radiusMeters: Math.min(5000, Math.max(10, v.radiusMeters)) })} />
    </Form.Item>
  );
}
