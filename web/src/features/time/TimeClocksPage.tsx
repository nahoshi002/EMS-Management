import { useQuery } from '@tanstack/react-query';
import { Alert, Badge, Button, Card, Checkbox, Drawer, Form, Input, InputNumber, Radio, Select, Space, Tabs, Tag, Typography } from 'antd';
import { useState } from 'react';
import { api, ifMatch, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { formatDateTime } from '@/shared/dates';
import { FormModal } from '@/shared/FormModal';
import { useDepartmentOptions } from '@/shared/lookups';
import { ConfirmButton, ExportButton } from '@/shared/PageParts';
import { EmployeeSelect } from '@/shared/pickers';
import { useApiMutation } from '@/shared/useApiMutation';
import { ClientTable } from '@/shared/ClientTable';
import { required } from '@/shared/forms';
import { tx } from '@/i18n';

type Device = Schemas['TimeClockDeviceViewDto'];
type Enrollment = Schemas['TimeClockEnrollmentViewDto'];
const t = tx.time.clock;

/** Máy chấm công LAN (chốt 2026-11-23: EMS kết nối máy qua IP tĩnh và tải lượt – mặc định; máy tự đẩy ADMS vẫn dùng được) và mã chấm công của nhân viên. */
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

type SaveDevice = Schemas['SaveTimeClockDeviceRequest'];
type Probe = Schemas['TimeClockProbeDto'];

/** Giá trị form từ máy đã lưu (mật khẩu kết nối không trả về API – để trống = giữ nguyên). */
const formValues = (d: Schemas['TimeClockDeviceDto']): SaveDevice => ({
  serialNumber: d.serialNumber, name: d.name, departmentId: d.departmentId, timeZoneOffsetMinutes: d.timeZoneOffsetMinutes,
  allowedAddress: d.allowedAddress, connectionMode: d.connectionMode, networkAddress: d.networkAddress, port: d.port, commKey: null, clearCommKey: false,
});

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
  const sync = useApiMutation(
    (d: Device) => unwrap(api.POST('/api/v1/Time_Clock_Device/{id}/Sync', { params: { path: { id: d.device.id } } })),
    {
      invalidate: [['timeClock']],
      success: (r) => (r.newLines > 0 ? t.syncResult(r.newLines, r.created, r.errors) : t.syncNothing(r.recordsOnDevice)),
    },
  );
  const current = editing && editing !== 'new' ? editing : null;

  return (
    <Space direction="vertical" style={{ width: '100%' }}>
      <Alert type="info" showIcon message={t.setupHint} />
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
      <ClientTable<Device>
        toolbar="full"
        onReload={() => void q.refetch()}
        onCreate={manage ? () => setEditing('new') : undefined} createLabel={t.addDevice}
        exportType="Time_Clock_Device"
        rowKey={(r) => r.device.id}
        size="small"
        loading={q.isFetching}
        dataSource={q.data ?? []}
        scroll={{ x: 1100 }}
        columns={[
          { title: t.serial, render: (_, r) => <Typography.Text code>{r.device.serialNumber}</Typography.Text> },
          { title: t.name, render: (_, r) => <>{r.device.name}<div style={{ color: 'var(--ems-text-secondary)', fontSize: 12 }}>{r.device.departmentId ? departments.name(r.device.departmentId) : ''}</div></> },
          {
            title: t.mode,
            render: (_, r) => r.device.connectionMode === 'Pull'
              ? <><Tag color="blue">{t.modes.Pull}</Tag><div style={{ fontSize: 12 }}>{r.device.networkAddress}:{r.device.port ?? 4370}{r.hasCommKey ? ` · ${t.hasCommKey}` : ''}</div></>
              : <Tag>{t.modes.Push}</Tag>,
          },
          {
            title: t.connection,
            render: (_, r) => r.device.status !== 'Active' ? <Tag>{t.inactive}</Tag>
              : <Badge status={r.online ? 'success' : 'error'} text={r.online ? t.online : t.offline} />,
          },
          { title: t.lastSeen, render: (_, r) => <>{formatDateTime(r.device.lastSeenAt)}<div style={{ color: 'var(--ems-text-secondary)', fontSize: 12 }}>{r.device.lastAddress ?? ''}</div></> },
          {
            title: t.lastSync,
            render: (_, r) => r.device.connectionMode !== 'Pull' ? '—' : (
              <>
                {formatDateTime(r.device.lastSyncAt)}
                {r.device.lastSyncError && <div style={{ color: 'var(--ems-danger)', fontSize: 12, maxWidth: 260 }}>{r.device.lastSyncError}</div>}
              </>
            ),
          },
          { title: t.lastBatch, render: (_, r) => formatDateTime(r.lastBatchAt) },
          { title: t.errorBatches, render: (_, r) => r.errorBatches > 0 ? <Tag color="red">{r.errorBatches}</Tag> : 0 },
          {
            title: '',
            render: (_, r) => (
              <Space wrap>
                {manage && r.device.connectionMode === 'Pull' && r.device.status === 'Active' && (
                  <Button size="small" type="primary" loading={sync.isPending && sync.variables === r} onClick={() => sync.mutate(r)}>{t.syncNow}</Button>
                )}
                <Button size="small" onClick={() => setLogOf(r)}>{t.log}</Button>
                {manage && <Button size="small" onClick={() => setEditing(r)}>{tx.common.edit}</Button>}
                {manage && (
                  <ConfirmButton title={`${r.device.status === 'Active' ? tx.common.deactivate : tx.common.activate}?`} onConfirm={() => toggle.mutate(r)}>
                    {r.device.status === 'Active' ? tx.common.deactivate : tx.common.activate}
                  </ConfirmButton>
                )}
              </Space>
            ),
          },
        ]}
      />
      <FormModal<SaveDevice>
        open={editing !== null}
        width={640}
        title={current ? `${tx.common.edit} · ${current.device.serialNumber}` : t.addDevice}
        initialValues={current ? formValues(current.device) : { timeZoneOffsetMinutes: 420, connectionMode: 'Pull' }}
        versioned={current ? {
          rowVersion: current.device.rowVersion,
          reload: async () => {
            const x = (await unwrap(api.GET('/api/v1/Time_Clock_Device'))).find((y) => y.device.id === current.device.id)?.device;
            if (!x) throw new Error(tx.common.notFound);
            return { values: formValues(x), rowVersion: x.rowVersion };
          },
          compare: [
            { name: 'name', label: t.name },
            { name: 'departmentId', label: t.department, format: (v) => departments.name(v as string | null) || '—' },
            { name: 'connectionMode', label: t.mode, format: (v) => t.modes[v as string] ?? '—' },
            { name: 'networkAddress', label: t.ip },
            { name: 'port', label: t.port },
            { name: 'timeZoneOffsetMinutes', label: t.timeZone },
            { name: 'allowedAddress', label: t.allowedAddress },
          ],
        } : undefined}
        onSubmit={(v, rv) => {
          const pull = v.connectionMode === 'Pull';
          const body: SaveDevice = {
            ...v,
            serialNumber: v.serialNumber?.trim() || null,
            departmentId: v.departmentId ?? null,
            allowedAddress: pull ? null : v.allowedAddress || null,
            timeZoneOffsetMinutes: v.timeZoneOffsetMinutes ?? null,
            networkAddress: pull ? v.networkAddress?.trim() || null : null,
            port: pull ? v.port ?? null : null,
            commKey: pull ? v.commKey ?? null : null,
            clearCommKey: v.clearCommKey ?? false,
          };
          return current
            ? unwrap(api.PATCH('/api/v1/Time_Clock_Device/{id}', { params: { path: { id: current.device.id } }, body, headers: ifMatch(rv ?? current.device.rowVersion) }))
            : unwrap(api.POST('/api/v1/Time_Clock_Device', { body }));
        }}
        invalidate={[['timeClock']]}
        onClose={() => setEditing(null)}
      >
        <DeviceFields editing={current} departments={departments.options} />
      </FormModal>
      <BatchDrawer device={logOf} onClose={() => setLogOf(null)} />
    </Space>
  );
}

/** Trường của form máy: cách kết nối; Pull → IP tĩnh, cổng, mật khẩu kết nối và nút "Tìm máy" (điền số serial đọc từ máy). */
function DeviceFields({ editing, departments }: { editing: Device | null; departments: { value: string; label: string }[] }) {
  const form = Form.useFormInstance<SaveDevice>();
  const mode = Form.useWatch('connectionMode', form) ?? 'Pull';
  const [probe, setProbe] = useState<Probe | null>(null);
  const [probeError, setProbeError] = useState<string | null>(null);
  const [probing, setProbing] = useState(false);
  const find = async () => {
    setProbe(null);
    setProbeError(null);
    const { networkAddress, port, commKey } = form.getFieldsValue();
    if (!networkAddress?.trim()) {
      form.setFields([{ name: 'networkAddress', errors: [t.ipRequired] }]);
      return;
    }
    setProbing(true);
    try {
      const result = await unwrap(api.POST('/api/v1/Time_Clock_Device/Probe', { body: { networkAddress: networkAddress.trim(), port: port ?? null, commKey: commKey ?? null } }));
      setProbe(result);
      if (!editing) form.setFieldsValue({ serialNumber: result.serialNumber, name: form.getFieldValue('name') || result.deviceName || undefined });
    } catch (e) {
      setProbeError(errorMessage(e));
    } finally {
      setProbing(false);
    }
  };
  const pull = mode === 'Pull';
  return (
    <>
      <Form.Item name="connectionMode" label={t.mode}>
        <Radio.Group optionType="button" options={[{ value: 'Pull', label: t.modes.Pull }, { value: 'Push', label: t.modes.Push }]} />
      </Form.Item>
      {pull && (
        <>
          <Space align="start" wrap>
            <Form.Item name="networkAddress" label={t.ip} rules={required} extra={t.ipHint} style={{ width: 230 }}>
              <Input placeholder="192.168.1.201" />
            </Form.Item>
            <Form.Item name="port" label={t.port} style={{ width: 110 }}><InputNumber min={1} max={65535} placeholder="4370" style={{ width: '100%' }} /></Form.Item>
            <Form.Item name="commKey" label={t.commKey} extra={editing?.hasCommKey ? t.commKeyKeep : t.commKeyHint} style={{ width: 200 }}>
              <InputNumber min={0} max={999999} style={{ width: '100%' }} />
            </Form.Item>
          </Space>
          {editing?.hasCommKey && <Form.Item name="clearCommKey" valuePropName="checked"><Checkbox>{t.clearCommKey}</Checkbox></Form.Item>}
          <Form.Item>
            <Button onClick={() => void find()} loading={probing}>{t.findDevice}</Button>
          </Form.Item>
          {probeError && <Alert type="error" showIcon message={probeError} style={{ marginBottom: 12 }} />}
          {probe && (
            <Alert
              type={probe.registeredDeviceId && probe.registeredDeviceId !== editing?.device.id || probe.registeredElsewhere ? 'warning' : 'success'}
              showIcon
              style={{ marginBottom: 12 }}
              message={t.found(probe.serialNumber)}
              description={(
                <>
                  <div>{[probe.deviceName, probe.platform, probe.firmware].filter(Boolean).join(' · ')}</div>
                  <div>{t.deviceTime}: {probe.deviceTime ? probe.deviceTime.replace('T', ' ') : '—'} · {t.counts(probe.users, probe.records)}</div>
                  {probe.registeredDeviceId && probe.registeredDeviceId !== editing?.device.id && <div>{t.alreadyRegistered}</div>}
                  {probe.registeredElsewhere && <div>{t.registeredElsewhere}</div>}
                  {editing && probe.serialNumber !== editing.device.serialNumber && <div>{t.serialDiffers}</div>}
                </>
              )}
            />
          )}
        </>
      )}
      <Form.Item name="serialNumber" label={t.serial} rules={pull ? [] : required} extra={pull ? t.serialFromDevice : t.serialHint}>
        <Input disabled={!!editing || pull} placeholder={pull ? t.serialAuto : undefined} />
      </Form.Item>
      <Form.Item name="name" label={t.name} rules={required}><Input /></Form.Item>
      <Form.Item name="departmentId" label={t.department}><Select allowClear showSearch optionFilterProp="label" options={departments} /></Form.Item>
      <Form.Item name="timeZoneOffsetMinutes" label={t.timeZone} extra={t.timeZoneHint}><InputNumber min={-720} max={840} /></Form.Item>
      {!pull && (
        <Form.Item name="allowedAddress" label={t.allowedAddress} extra={t.allowedAddressHint} rules={required}><Input placeholder="192.168.1.0/24" /></Form.Item>
      )}
    </>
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
        <ClientTable<Schemas['TimeClockBatchDto']>
          rowKey="id"
          size="small"
          loading={q.isFetching}
          dataSource={q.data ?? []}
          pageSize={20}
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
      <Space>
        {manage && <Button type="primary" onClick={() => setAdding(true)}>{t.addPin}</Button>}
        <ExportButton type="Time_Clock_Enrollment" />
      </Space>
      <ClientTable<Enrollment>
        rowKey={(r) => r.enrollment.id}
        size="small"
        loading={q.isFetching}
        dataSource={q.data ?? []}
        pageSize={50}
        columns={[
          { title: t.pin, render: (_, r) => <Typography.Text code>{r.enrollment.pin}</Typography.Text> },
          { title: tx.time.employee, render: (_, r) => `${r.employeeCode} – ${r.employeeName}` },
          { title: tx.common.status, render: (_, r) => <Tag color={r.enrollment.status === 'Active' ? 'green' : 'default'}>{t.pinStatuses[r.enrollment.status] ?? r.enrollment.status}</Tag> },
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
        <Form.Item name="employeeId" label={tx.time.employee} rules={required}><EmployeeSelect /></Form.Item>
        <Form.Item name="pin" label={t.pin} rules={required} extra={t.pinFieldHint}><Input /></Form.Item>
      </FormModal>
    </Space>
  );
}
