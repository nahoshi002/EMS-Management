import { useQuery } from '@tanstack/react-query';
import { Button, Card, Form, Input, InputNumber, Radio, Select, Space, Switch, Typography } from 'antd';
import dayjs from 'dayjs';
import { useState } from 'react';
import { api, ifMatch, unwrap, type Schemas } from '@/api/client';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { FormModal } from '@/shared/FormModal';
import { StatusTag } from '@/shared/StatusTag';
import { useApiMutation } from '@/shared/useApiMutation';
import { DIRECTIONS, useDocumentTypes } from './RegistryParts';
import { DepartmentSelect } from '@/shared/pickers';
import { ClientTable } from '@/shared/ClientTable';
import { required } from '@/shared/forms';
import { tx } from '@/i18n';

type DocType = Schemas['DocumentTypeDto'];
type ProfileView = Schemas['AttachmentProfileViewDto'];
type TypeForm = Schemas['SaveDocumentTypeRequest'];
type ProfileForm = Schemas['SaveAttachmentProfileRequest'];
const t = tx.document;

const NUMBER_MODES = ['Manual', 'Auto', 'None'] as const;
const ISSUER_MODES = ['Company', 'Department', 'Document'] as const;
const APPROVAL_MODES = ['Inherit', 'Always', 'Never'] as const;
/** Mã nơi đính kèm – trùng AttachmentContexts.All ở máy chủ (TN-12). */
export const ATTACHMENT_CONTEXTS = Object.keys(t.attachmentContexts);

/**
 * Xem trước số theo mẫu (cùng quy tắc DocumentNumberPattern.Render ở máy chủ). Giá trị mẫu: {co_quan} = BVHN (bệnh viện) hoặc mã phòng/khoa minh họa,
 * {don_vi_soan} = TCCB.
 */
export function previewNumber(pattern: string | null | undefined, symbol: string | null | undefined, issuerMode: string = 'Company'): string {
  if (!pattern?.includes('{so}')) return '';
  const now = dayjs();
  return pattern
    .replaceAll('{so}', '12')
    .replaceAll('{nam}', now.format('YYYY'))
    .replaceAll('{thang}', now.format('MM'))
    .replaceAll('{ky_hieu}', symbol?.trim() || 'QĐ')
    .replaceAll('{co_quan}', issuerMode === 'Company' ? 'BVHN' : 'KCC')
    .replaceAll('{don_vi_soan}', 'TCCB');
}

function typeValues(x: DocType): TypeForm {
  return {
    code: x.code, name: x.name, symbol: x.symbol, retentionYears: x.retentionYears,
    numberMode: x.numberMode, numberPattern: x.numberPattern ?? null, approvalMode: x.approvalMode,
    issuerMode: x.issuerMode, issuerDepartmentId: x.issuerDepartmentId ?? null,
  };
}

/** Ô mẫu số + ví dụ (chỉ hiện khi đánh số tự động). */
function NumberPatternField() {
  const mode = Form.useWatch<string | undefined>('numberMode');
  const pattern = Form.useWatch<string | undefined>('numberPattern');
  const symbol = Form.useWatch<string | undefined>('symbol');
  const issuerMode = Form.useWatch<string | undefined>('issuerMode') ?? 'Company';
  if (mode !== 'Auto') return null;
  const example = previewNumber(pattern, symbol, issuerMode);
  return (
    <>
    <Form.Item name="issuerMode" label={t.issuerMode} rules={required} extra={t.issuerHint}>
      <Radio.Group optionType="button" options={ISSUER_MODES.map((m) => ({ value: m, label: t.issuerModes[m] }))} />
    </Form.Item>
    {issuerMode === 'Department' && (
      <Form.Item name="issuerDepartmentId" label={t.issuerDepartment} rules={required}>
        <DepartmentSelect allowClear={false} />
      </Form.Item>
    )}
    <Form.Item name="numberPattern" label={t.numberPattern} rules={[
      ...required,
      { validator: (_, v?: string) => (!v || /\{so\}/.test(v) ? Promise.resolve() : Promise.reject(new Error(t.numberPatternHint))) },
    ]} extra={<>{t.numberPatternHint}{example && <><br />{t.numberPreview}: <Typography.Text strong>{example}</Typography.Text></>}</>}>
      <Input maxLength={100} placeholder="{so}/{ky_hieu}-{co_quan}" />
    </Form.Item>
    </>
  );
}

/**
 * Danh mục loại văn bản (chốt 2026-11-14): mã, tên, ký hiệu, thời hạn lưu; ngừng thay xóa.
 * TN-12 (2026-12-10): cách đánh số (nhập tay / tự động theo mẫu / không đánh số), chế độ duyệt theo loại, cấu hình nơi đính kèm.
 */
export function DocumentTypesPage() {
  const { can } = useAuth();
  const manage = can(P.document.typeManage);
  const [editing, setEditing] = useState<DocType | 'new' | null>(null);
  const [editingProfile, setEditingProfile] = useState<ProfileView | 'new' | null>(null);
  const q = useDocumentTypes(true);
  const profiles = useQuery({
    queryKey: ['documentAttachmentProfile', 'list'],
    queryFn: () => unwrap(api.GET('/api/v1/Document_Attachment_Profile')),
  });
  const toggle = useApiMutation(
    (x: DocType) => x.status === 'Active'
      ? unwrap(api.POST('/api/v1/Document_Type/{id}/Deactivate', { params: { path: { id: x.id } }, headers: ifMatch(x.rowVersion) }))
      : unwrap(api.POST('/api/v1/Document_Type/{id}/Activate', { params: { path: { id: x.id } }, headers: ifMatch(x.rowVersion) })),
    { invalidate: [['documentType'], ['documentAttachmentProfile']] },
  );
  const toggleProfile = useApiMutation(
    (x: ProfileView) => x.profile.status === 'Active'
      ? unwrap(api.POST('/api/v1/Document_Attachment_Profile/{id}/Deactivate', { params: { path: { id: x.profile.id } }, headers: ifMatch(x.profile.rowVersion) }))
      : unwrap(api.POST('/api/v1/Document_Attachment_Profile/{id}/Activate', { params: { path: { id: x.profile.id } }, headers: ifMatch(x.profile.rowVersion) })),
    { invalidate: [['documentAttachmentProfile']] },
  );
  const current = editing === 'new' ? null : editing;
  const currentProfile = editingProfile === 'new' ? null : editingProfile;
  const usedContexts = new Set((profiles.data ?? []).map((p) => p.profile.context));
  const activeTypes = (q.data ?? []).filter((x) => x.status === 'Active');

  return (
    <Space direction="vertical" size="large" style={{ width: '100%' }}>
      <Card title={t.types}>
        <ClientTable<DocType> toolbar="full" onReload={() => void q.refetch()} exportType="Document_Type" exportParams={{ Include_Inactive: true }}
          onCreate={manage ? () => setEditing('new') : undefined} createLabel={t.addType}
          rowKey="id" size="small" loading={q.isFetching} dataSource={q.data ?? []}
          columns={[
            { title: t.typeCode, dataIndex: 'code', width: 110 },
            { title: t.symbol, dataIndex: 'symbol', width: 90 },
            { title: t.typeName, dataIndex: 'name' },
            {
              title: t.numberMode, dataIndex: 'numberMode', width: 220,
              render: (v: string, x) => (
                <Space direction="vertical" size={0}>
                  <span>{t.numberModes[v] ?? v}</span>
                  {v === 'Auto' && x.numberPattern && <Typography.Text type="secondary" style={{ fontSize: 12 }}>{x.numberPattern} → {previewNumber(x.numberPattern, x.symbol, x.issuerMode)}</Typography.Text>}
                  {v === 'Auto' && <Typography.Text type="secondary" style={{ fontSize: 12 }}>{t.issuerMode}: {t.issuerModes[x.issuerMode] ?? x.issuerMode}</Typography.Text>}
                </Space>
              ),
            },
            { title: t.approvalMode, dataIndex: 'approvalMode', width: 170, render: (v: string) => t.approvalModes[v] ?? v },
            { title: t.retentionYears, dataIndex: 'retentionYears', width: 140, render: (v: number | null) => v ?? t.forever },
            { title: tx.common.status, dataIndex: 'status', width: 130, render: (v: string) => <StatusTag status={v} /> },
            {
              title: '', width: 150,
              render: (_, x) => manage && (
                <Space>
                  <Button size="small" onClick={() => setEditing(x)}>{tx.common.edit}</Button>
                  <Switch size="small" checked={x.status === 'Active'} onChange={() => toggle.mutate(x)} aria-label={`${tx.common.status} ${x.code}`} />
                </Space>
              ),
            },
          ]} />
      </Card>

      <Card title={t.attachmentProfiles}>
        <Typography.Paragraph type="secondary">{t.attachmentProfilesHint}</Typography.Paragraph>
        <ClientTable<ProfileView> onReload={() => void profiles.refetch()}
          onCreate={manage && usedContexts.size < ATTACHMENT_CONTEXTS.length ? () => setEditingProfile('new') : undefined} createLabel={t.addProfile}
          rowKey={(x) => x.profile.id} size="small" loading={profiles.isFetching} dataSource={profiles.data ?? []}
          columns={[
            { title: t.attachmentContext, key: 'context', render: (_, x) => t.attachmentContexts[x.profile.context] ?? x.profile.context },
            { title: t.defaultType, key: 'type', render: (_, x) => `${x.typeSymbol} – ${x.typeName}` },
            { title: t.direction, key: 'direction', width: 110, render: (_, x) => t.directions[x.profile.direction as keyof typeof t.directions] ?? x.profile.direction },
            { title: t.nameTemplate, key: 'template', render: (_, x) => x.profile.nameTemplate },
            { title: t.numberMode, key: 'numberMode', width: 160, render: (_, x) => t.numberModes[x.numberMode] ?? x.numberMode },
            { title: t.approvalMode, key: 'approvalMode', width: 160, render: (_, x) => t.approvalModes[x.approvalMode] ?? x.approvalMode },
            { title: tx.common.status, key: 'status', width: 130, render: (_, x) => <StatusTag status={x.profile.status} /> },
            {
              title: '', width: 150,
              render: (_, x) => manage && (
                <Space>
                  <Button size="small" onClick={() => setEditingProfile(x)}>{tx.common.edit}</Button>
                  <Switch size="small" checked={x.profile.status === 'Active'} onChange={() => toggleProfile.mutate(x)}
                    aria-label={`${tx.common.status} ${x.profile.context}`} />
                </Space>
              ),
            },
          ]} />
      </Card>

      <FormModal<TypeForm> open={editing !== null} title={current ? t.editType : t.addType} width={640}
        initialValues={current ? typeValues(current) : { numberMode: 'Manual', approvalMode: 'Inherit', issuerMode: 'Company' }}
        versioned={current ? {
          rowVersion: current.rowVersion,
          reload: async () => {
            const x = (await unwrap(api.GET('/api/v1/Document_Type', { params: { query: { Include_Inactive: true } } }))).find((y) => y.id === current.id);
            if (!x) throw new Error(tx.common.notFound);
            return { values: typeValues(x), rowVersion: x.rowVersion };
          },
          compare: [
            { name: 'name', label: t.typeName },
            { name: 'symbol', label: t.symbol },
            { name: 'retentionYears', label: t.retentionYears },
            { name: 'numberMode', label: t.numberMode },
            { name: 'numberPattern', label: t.numberPattern },
            { name: 'issuerMode', label: t.issuerMode },
            { name: 'approvalMode', label: t.approvalMode },
          ],
        } : undefined}
        onSubmit={(v, rv) => {
          const auto = v.numberMode === 'Auto';
          const issuerMode = auto ? v.issuerMode ?? 'Company' : current?.issuerMode ?? 'Company';
          const body = {
            ...v, retentionYears: v.retentionYears ?? null, numberPattern: auto ? v.numberPattern ?? null : null,
            issuerMode, issuerDepartmentId: issuerMode === 'Department' ? (auto ? v.issuerDepartmentId : current?.issuerDepartmentId) ?? null : null,
          };
          return current
            ? unwrap(api.PATCH('/api/v1/Document_Type/{id}', { params: { path: { id: current.id } }, body: { ...body, code: current.code }, headers: ifMatch(rv ?? current.rowVersion) }))
            : unwrap(api.POST('/api/v1/Document_Type', { body }));
        }}
        invalidate={[['documentType'], ['documentAttachmentProfile']]} onClose={() => setEditing(null)}>
        <Space wrap align="start">
          <Form.Item name="code" label={t.typeCode} rules={required} style={{ width: 160 }}><Input maxLength={30} disabled={!!current} /></Form.Item>
          <Form.Item name="symbol" label={t.symbol} rules={required} extra={t.symbolHint} style={{ width: 260 }}><Input maxLength={20} /></Form.Item>
        </Space>
        <Form.Item name="name" label={t.typeName} rules={required}><Input maxLength={200} /></Form.Item>
        <Form.Item name="retentionYears" label={t.retentionYears} extra={t.retentionHint}><InputNumber min={1} max={100} /></Form.Item>
        <Form.Item name="numberMode" label={t.numberMode} rules={required}>
          <Radio.Group optionType="button" options={NUMBER_MODES.map((m) => ({ value: m, label: t.numberModes[m] }))} />
        </Form.Item>
        <NumberPatternField />
        <Form.Item name="approvalMode" label={t.approvalMode} rules={required} extra={t.approvalModeHint}>
          <Radio.Group optionType="button" options={APPROVAL_MODES.map((m) => ({ value: m, label: t.approvalModes[m] }))} />
        </Form.Item>
      </FormModal>

      <FormModal<ProfileForm> open={editingProfile !== null} title={currentProfile ? t.editProfile : t.addProfile}
        initialValues={currentProfile
          ? { context: currentProfile.profile.context, documentTypeId: currentProfile.profile.documentTypeId, direction: currentProfile.profile.direction, nameTemplate: currentProfile.profile.nameTemplate }
          : { direction: 'Internal' }}
        versioned={currentProfile ? {
          rowVersion: currentProfile.profile.rowVersion,
          reload: async () => {
            const x = (await unwrap(api.GET('/api/v1/Document_Attachment_Profile'))).find((y) => y.profile.id === currentProfile.profile.id);
            if (!x) throw new Error(tx.common.notFound);
            return {
              values: { context: x.profile.context, documentTypeId: x.profile.documentTypeId, direction: x.profile.direction, nameTemplate: x.profile.nameTemplate },
              rowVersion: x.profile.rowVersion,
            };
          },
          compare: [
            { name: 'documentTypeId', label: t.defaultType },
            { name: 'direction', label: t.direction },
            { name: 'nameTemplate', label: t.nameTemplate },
          ],
        } : undefined}
        onSubmit={(v, rv) => currentProfile
          ? unwrap(api.PATCH('/api/v1/Document_Attachment_Profile/{id}', { params: { path: { id: currentProfile.profile.id } }, body: { ...v, context: currentProfile.profile.context }, headers: ifMatch(rv ?? currentProfile.profile.rowVersion) }))
          : unwrap(api.POST('/api/v1/Document_Attachment_Profile', { body: v }))}
        invalidate={[['documentAttachmentProfile']]} onClose={() => setEditingProfile(null)}>
        <Form.Item name="context" label={t.attachmentContext} rules={required}>
          <Select disabled={!!currentProfile} showSearch optionFilterProp="label"
            options={ATTACHMENT_CONTEXTS.filter((c) => currentProfile || !usedContexts.has(c)).map((c) => ({ value: c, label: t.attachmentContexts[c] }))} />
        </Form.Item>
        <Form.Item name="documentTypeId" label={t.defaultType} rules={required}>
          <Select showSearch optionFilterProp="label"
            options={activeTypes.map((x) => ({ value: x.id, label: `${x.symbol} – ${x.name} · ${t.numberModes[x.numberMode] ?? x.numberMode}` }))} />
        </Form.Item>
        <Form.Item name="direction" label={t.direction} rules={required}>
          <Radio.Group optionType="button" options={DIRECTIONS.map((d) => ({ value: d, label: t.directions[d] }))} />
        </Form.Item>
        <Form.Item name="nameTemplate" label={t.nameTemplate} rules={required} extra={t.nameTemplateHint}>
          <Input maxLength={200} placeholder="Chứng chỉ – {ma_nv} {ten_nv}" />
        </Form.Item>
      </FormModal>
    </Space>
  );
}
