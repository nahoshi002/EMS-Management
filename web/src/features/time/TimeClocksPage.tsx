import { useQuery } from '@tanstack/react-query';
import { Alert, Badge, Button, Card, Drawer, Form, Input, InputNumber, Select, Space, Table, Tabs, Tag, Typography } from 'antd';
import { useState } from 'react';
import { api, ifMatch, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { vi } from '@/i18n/vi';
import { formatDateTime } from '@/shared/dates';
import { FormModal } from '@/shared/FormModal';
import { useDepartmentOptions } from '@/shared/lookups';
import { ConfirmButton } from '@/shared/PageParts';
import { EmployeeSelect } from '@/shared/pickers';
import { useApiMutation } from '@/shared/useApiMutation';

type Device = Schemas['TimeClockDeviceViewDto'];
type Enrollment = Schemas['TimeClockEnrollmentViewDto'];
const required = [{ required: true, message: vi.common.required }];
const t = vi.time.clock;

/** Máy chấm công LAN (chốt 2026-11-14: ZKTeco tự đẩy ADMS/iClock) và mã chấm công của nhân viên. */
export function TimeClocksPage() {
  return (
    <Card title={t.title}>
      <Tabs items={[
        { key: 'devices', label: t.devices, children: <DevicesTab /> },
        { key: 'pins', label: t.enrollments, children: <EnrollmentsTab /> },
      ]} />
    </Card>
  );
}

function DevicesTab() {
  const { can } = useAuth();
  const manage = can(P.timeClock.manage);
  const departments = useDepartmentOptions();
  const [editing, setEditing] = useState<Device | 'new' | null>(null);
  const [logOf, setLogOf] = useState<Device | null>(null);
  const q = useQuery({ queryKey: ['timeClock', 'devices'], queryFn: () => unwrap(api.GET('/api/v1/Time_Clock_Device')), refetchInterval: 60_000 });
  const toggle = useApiMutation(
    (d: Device) => unwrap(d.device.status === 'Active'
      ? api.POST('/api/v1/Time_Clock_Device/{id}/Deactivate', { params: { path: { id: d.device.id } }, headers: ifMatch(d.device.rowVersion) })
      : api.POST('/api/v1/Time_Clock_Device/{id}/Activate', { params: { path: { id: d.device.id } }, headers: ifMatch(d.device.rowVersion) })),
    { invalidate: [['timeClock']] },
  );
  const current = editing && editing !== 'new' ? editing.device : null;

  return (
    <Space direction="vertical" style={{ width: '100%' }}>
      <Alert type="info" showIcon message={t.setupHint} />
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
      {manage && <Button type="primary" onClick={() => setEditing('new')}>{t.addDevice}</Button>}
      <Table<Device>
        rowKey={(r) => r.device.id}
        size="small"
        loading={q.isFetching}
        dataSource={q.data ?? []}
        pagination={false}
        columns={[
          { title: t.serial, render: (_, r) => <Typography.Text code>{r.device.serialNumber}</Typography.Text> },
          { title: t.name, render: (_, r) => <>{r.device.name}<div style={{ color: '#888', fontSize: 12 }}>{r.device.departmentId ? departments.name(r.device.departmentId) : ''}</div></> },
          {
            title: t.connection,
            render: (_, r) => r.device.status !== 'Active' ? <Tag>{t.inactive}</Tag>
              : <Badge status={r.online ? 'success' : 'error'} text={r.online ? t.online : t.offline} />,
          },
          { title: t.lastSeen, render: (_, r) => <>{formatDateTime(r.device.lastSeenAt)}<div style={{ color: '#888', fontSize: 12 }}>{r.device.lastAddress ?? ''}</div></> },
          { title: t.lastBatch, render: (_, r) => formatDateTime(r.lastBatchAt) },
          { title: t.errorBatches, render: (_, r) => r.errorBatches > 0 ? <Tag color="red">{r.errorBatches}</Tag> : 0 },
          {
            title: '',
            render: (_, r) => (
              <Space>
                <Button size="small" onClick={() => setLogOf(r)}>{t.log}</Button>
                {manage && <Button size="small" onClick={() => setEditing(r)}>{vi.common.edit}</Button>}
                {manage && (
                  <ConfirmButton title={`${r.device.status === 'Active' ? vi.common.deactivate : vi.common.activate}?`} onConfirm={() => toggle.mutate(r)}>
                    {r.device.status === 'Active' ? vi.common.deactivate : vi.common.activate}
                  </ConfirmButton>
                )}
              </Space>
            ),
          },
        ]}
      />
      <FormModal<Schemas['SaveTimeClockDeviceRequest']>
        open={editing !== null}
        title={current ? `${vi.common.edit} · ${current.serialNumber}` : t.addDevice}
        initialValues={current
          ? { serialNumber: current.serialNumber, name: current.name, departmentId: current.departmentId, timeZoneOffsetMinutes: current.timeZoneOffsetMinutes, allowedAddress: current.allowedAddress }
          : { timeZoneOffsetMinutes: 420 }}
        versioned={current ? {
          rowVersion: current.rowVersion,
          reload: async () => {
            const x = (await unwrap(api.GET('/api/v1/Time_Clock_Device'))).find((y) => y.device.id === current.id)?.device;
            if (!x) throw new Error(vi.common.notFound);
            return { values: { serialNumber: x.serialNumber, name: x.name, departmentId: x.departmentId, timeZoneOffsetMinutes: x.timeZoneOffsetMinutes, allowedAddress: x.allowedAddress }, rowVersion: x.rowVersion };
          },
          compare: [
            { name: 'name', label: t.name },
            { name: 'departmentId', label: t.department, format: (v) => departments.name(v as string | null) || '—' },
            { name: 'timeZoneOffsetMinutes', label: t.timeZone },
            { name: 'allowedAddress', label: t.allowedAddress },
          ],
        } : undefined}
        onSubmit={(v, rv) => {
          const body = { ...v, departmentId: v.departmentId ?? null, allowedAddress: v.allowedAddress || null, timeZoneOffsetMinutes: v.timeZoneOffsetMinutes ?? null };
          return current
            ? unwrap(api.PATCH('/api/v1/Time_Clock_Device/{id}', { params: { path: { id: current.id } }, body, headers: ifMatch(rv ?? current.rowVersion) }))
            : unwrap(api.POST('/api/v1/Time_Clock_Device', { body }));
        }}
        invalidate={[['timeClock']]}
        onClose={() => setEditing(null)}
      >
        <Form.Item name="serialNumber" label={t.serial} rules={required} extra={t.serialHint}><Input disabled={!!current} /></Form.Item>
        <Form.Item name="name" label={t.name} rules={required}><Input /></Form.Item>
        <Form.Item name="departmentId" label={t.department}><Select allowClear showSearch optionFilterProp="label" options={departments.options} /></Form.Item>
        <Form.Item name="timeZoneOffsetMinutes" label={t.timeZone} extra={t.timeZoneHint}><InputNumber min={-720} max={840} /></Form.Item>
        <Form.Item name="allowedAddress" label={t.allowedAddress} extra={t.allowedAddressHint}><Input placeholder="192.168.1.0/24" /></Form.Item>
      </FormModal>
      <BatchDrawer device={logOf} onClose={() => setLogOf(null)} />
    </Space>
  );
}

function BatchDrawer({ device, onClose }: { device: Device | null; onClose: () => void }) {
  const { can } = useAuth();
  const [errorsOnly, setErrorsOnly] = useState(false);
  const q = useQuery({
    queryKey: ['timeClock', 'batches', device?.device.id, errorsOnly],
    queryFn: () => unwrap(api.GET('/api/v1/Time_Clock_Device/{id}/Batch', { params: { path: { id: device!.device.id }, query: { Errors_Only: errorsOnly } } })),
    enabled: device !== null,
  });
  const reprocess = useApiMutation(
    (id: string) => unwrap(api.POST('/api/v1/Time_Clock_Batch/{id}/Reprocess', { params: { path: { id } } })),
    { invalidate: [['timeClock']] },
  );
  return (
    <Drawer open={device !== null} onClose={onClose} width={900} destroyOnHidden title={device ? `${t.log} · ${device.device.name}` : ''}>
      <Space direction="vertical" style={{ width: '100%' }}>
        <Select<string> value={errorsOnly ? 'errors' : 'all'} onChange={(v) => setErrorsOnly(v === 'errors')} style={{ width: 220 }}
          options={[{ value: 'all', label: t.allBatches }, { value: 'errors', label: t.errorBatchesOnly }]} />
        <Table<Schemas['TimeClockBatchDto']>
          rowKey="id"
          size="small"
          loading={q.isFetching}
          dataSource={q.data ?? []}
          pagination={{ pageSize: 20, hideOnSinglePage: true }}
          expandable={{ rowExpandable: (b) => !!b.errorDetail, expandedRowRender: (b) => <pre style={{ whiteSpace: 'pre-wrap', margin: 0 }}>{b.errorDetail}</pre> }}
          columns={[
            { title: t.receivedAt, dataIndex: 'receivedAt', render: (v: string) => formatDateTime(v) },
            { title: t.lines, dataIndex: 'lineCount' },
            { title: t.created, dataIndex: 'createdCount' },
            { title: t.duplicates, dataIndex: 'duplicateCount' },
            { title: t.errors, dataIndex: 'errorCount', render: (v: number) => v > 0 ? <Tag color="red">{v}</Tag> : 0 },
            {
              title: '',
              render: (_, b) => b.errorCount > 0 && can(P.timeClock.manage) && (
                <ConfirmButton title={`${t.reprocess}?`} onConfirm={() => reprocess.mutate(b.id)}>{t.reprocess}</ConfirmButton>
              ),
            },
          ]}
        />
      </Space>
    </Drawer>
  );
}

function EnrollmentsTab() {
  const { can } = useAuth();
  const manage = can(P.timeClock.manage);
  const [adding, setAdding] = useState(false);
  const q = useQuery({ queryKey: ['timeClock', 'enrollments'], queryFn: () => unwrap(api.GET('/api/v1/Time_Clock_Enrollment', { params: { query: {} } })) });
  const revoke = useApiMutation(
    (e: Enrollment) => unwrap(api.POST('/api/v1/Time_Clock_Enrollment/{id}/Revoke', { params: { path: { id: e.enrollment.id } }, headers: ifMatch(e.enrollment.rowVersion) })),
    { invalidate: [['timeClock']] },
  );
  return (
    <Space direction="vertical" style={{ width: '100%' }}>
      <Alert type="info" showIcon message={t.pinHint} />
      {manage && <Button type="primary" onClick={() => setAdding(true)}>{t.addPin}</Button>}
      <Table<Enrollment>
        rowKey={(r) => r.enrollment.id}
        size="small"
        loading={q.isFetching}
        dataSource={q.data ?? []}
        pagination={{ pageSize: 50, hideOnSinglePage: true }}
        columns={[
          { title: t.pin, render: (_, r) => <Typography.Text code>{r.enrollment.pin}</Typography.Text> },
          { title: vi.time.employee, render: (_, r) => `${r.employeeCode} – ${r.employeeName}` },
          { title: vi.common.status, render: (_, r) => <Tag color={r.enrollment.status === 'Active' ? 'green' : 'default'}>{t.pinStatuses[r.enrollment.status] ?? r.enrollment.status}</Tag> },
          {
            title: '',
            render: (_, r) => manage && r.enrollment.status === 'Active' && (
              <ConfirmButton title={`${t.revoke}?`} onConfirm={() => revoke.mutate(r)}>{t.revoke}</ConfirmButton>
            ),
          },
        ]}
      />
      <FormModal<Schemas['SaveTimeClockEnrollmentRequest']> open={adding} title={t.addPin}
        onSubmit={(v) => unwrap(api.POST('/api/v1/Time_Clock_Enrollment', { body: { employeeId: v.employeeId, pin: v.pin.trim() } }))}
        invalidate={[['timeClock']]} onClose={() => setAdding(false)}>
        <Form.Item name="employeeId" label={vi.time.employee} rules={required}><EmployeeSelect /></Form.Item>
        <Form.Item name="pin" label={t.pin} rules={required} extra={t.pinFieldHint}><Input /></Form.Item>
      </FormModal>
    </Space>
  );
}
