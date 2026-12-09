import { useQuery, useQueryClient } from '@tanstack/react-query';
import { Alert, App, Button, Checkbox, Collapse, Drawer, Empty, Input, List, Modal, Select, Space, Switch, Tag, Tooltip, Typography } from 'antd';
import { useEffect, useMemo, useRef, useState } from 'react';
import { api, ifMatch, unwrap, type Schemas } from '@/api/client';
import { ApiError, errorMessage } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { tx } from '@/i18n';

type Role = Schemas['RoleDto'];
type Permission = Schemas['PermissionDto'];
type Template = Schemas['RoleTemplateDto'];

const r = tx.role;
const POLICIES = ['Assignment', 'Department', 'Self'] as const;
// Thứ tự module theo menu; mã lạ xếp cuối.
const MODULE_ORDER = ['ORG', 'IAM', 'HR', 'CER', 'TRN', 'TIME', 'PAY', 'AST', 'EQC', 'DOC', 'EML', 'FIN', 'PUR', 'INV', 'PRJ', 'RSK', 'CRM', 'CASE', 'SYS'];
// Xem trước, rồi tạo/sửa/trình, cuối cùng các thao tác đặc biệt – trong cùng đối tượng.
const ACTION_ORDER = ['Read', 'Create', 'Update', 'Manage', 'Submit', 'Report'];

/** "Company" là giá trị cũ của "theo phân công". */
const normalizePolicy = (p: string | undefined) => (p === 'Department' || p === 'Self' ? p : 'Assignment');

/**
 * Nhóm chức năng trong mỗi phân hệ (chốt 2026-12-10 "gom theo chức năng"): chỉ là cách trình bày, mã quyền giữ nguyên.
 * Quyền đánh dấu nhạy cảm luôn vào nhóm "Nhạy cảm" để người gán thấy rõ.
 */
const FUNCTION_ORDER = ['view', 'edit', 'process', 'report', 'sensitive'] as const;
const VIEW_ACTIONS = new Set(['Read', 'ReadInternal', 'Download', 'Use']);
const EDIT_ACTIONS = new Set(['Create', 'Update', 'Manage', 'Edit', 'Record', 'Submit']);
const REPORT_ACTIONS = new Set(['Report', 'Export', 'Import']);
const SENSITIVE_ACTIONS = new Set(['ReadRestricted', 'Identity', 'BankAccount', 'ViewSelfie', 'ManageIntegration', 'Override', 'ShareExternal',
  'ResetPassword', 'TechnicalStatus']);
export function permissionFunction(p: { action: string; sensitive: boolean }): (typeof FUNCTION_ORDER)[number] {
  if (p.sensitive || SENSITIVE_ACTIONS.has(p.action)) return 'sensitive';
  if (VIEW_ACTIONS.has(p.action)) return 'view';
  if (EDIT_ACTIONS.has(p.action)) return 'edit';
  if (REPORT_ACTIONS.has(p.action)) return 'report';
  return 'process';
}

function PermissionTags({ p }: { p: Pick<Permission, 'sensitive' | 'companyWideOnly' | 'obsolete'> }) {
  return (
    <>
      {p.sensitive && <Tooltip title={r.tagHelp.sensitive}><Tag color="red">{r.tags.sensitive}</Tag></Tooltip>}
      {p.companyWideOnly && <Tooltip title={r.tagHelp.companyWide}><Tag color="gold">{r.tags.companyWide}</Tag></Tooltip>}
      {p.obsolete && <Tooltip title={r.tagHelp.obsolete}><Tag>{r.tags.obsolete}</Tag></Tooltip>}
    </>
  );
}

/** FR-IAM-002/003 + chốt 2026-11-14: tập quyền của vai trò theo phân hệ, có tên/mô tả, giới hạn phạm vi, mẫu sổ 06 và bước xem lại trước khi lưu. */
export function RolePermissionsDrawer({ role, onClose }: { role: Role | null; onClose: () => void }) {
  const { can } = useAuth();
  const canEdit = can(P.role.update);
  const queryClient = useQueryClient();
  const { message } = App.useApp();
  const [filter, setFilter] = useState('');
  const [onlySelected, setOnlySelected] = useState(false);
  const [onlySensitive, setOnlySensitive] = useState(false);
  const [selected, setSelected] = useState<Map<string, string>>(new Map());
  const [reviewing, setReviewing] = useState(false);
  const [templateOpen, setTemplateOpen] = useState(false);
  const [templateCode, setTemplateCode] = useState<string>();
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState<string | null>(null);
  /** Khi gặp 412: tải bản mới nhưng giữ lựa chọn của người dùng (không ghi đè bằng dữ liệu máy chủ). */
  const keepSelection = useRef(false);

  const detail = useQuery({
    queryKey: ['role', 'detail', role?.id],
    queryFn: () => unwrap(api.GET('/api/v1/Role/{id}', { params: { path: { id: role!.id } } })),
    enabled: role !== null,
  });
  const all = useQuery({
    queryKey: ['permission', 'all'],
    queryFn: () => unwrap(api.GET('/api/v1/Permission')),
    enabled: role !== null && can(P.permission.read),
    staleTime: 5 * 60_000,
  });
  const templates = useQuery({
    queryKey: ['role', 'templates'],
    queryFn: () => unwrap(api.GET('/api/v1/Role_Template')),
    enabled: templateOpen,
    staleTime: 30 * 60_000,
  });

  useEffect(() => {
    if (!detail.data) return;
    if (keepSelection.current) {
      keepSelection.current = false;
      return;
    }
    setError(null);
    setSelected(new Map(detail.data.permissions.map((p) => [p.permissionId, normalizePolicy(p.scopePolicy)])));
  }, [detail.data]);

  const catalogue: Permission[] = useMemo(
    () =>
      all.data ??
      (detail.data?.permissions ?? []).map((p) => ({
        id: p.permissionId, code: p.permissionCode, resource: p.permissionCode.split('.')[1] ?? '', action: p.permissionCode.split('.')[2] ?? '',
        sensitiveField: null, module: p.permissionCode.split('.')[0] ?? '', name: p.permissionCode, description: '', sensitive: false, companyWideOnly: false, obsolete: false,
      })),
    [all.data, detail.data],
  );
  const byId = useMemo(() => new Map(catalogue.map((p) => [p.id, p])), [catalogue]);
  const byCode = useMemo(() => new Map(catalogue.map((p) => [p.code, p])), [catalogue]);

  const groups = useMemo(() => {
    const f = filter.trim().toLowerCase();
    const visible = catalogue.filter((p) =>
      (!f || p.code.toLowerCase().includes(f) || (p.name ?? '').toLowerCase().includes(f) || (p.description ?? '').toLowerCase().includes(f))
      && (!onlySelected || selected.has(p.id)) && (!onlySensitive || p.sensitive));
    const rank = (a: string) => (ACTION_ORDER.indexOf(a) + 1 || ACTION_ORDER.length + 1);
    const modules = [...new Set(visible.map((p) => p.module || p.code.split('.')[0]))]
      .sort((a, b) => (MODULE_ORDER.indexOf(a) + 1 || 99) - (MODULE_ORDER.indexOf(b) + 1 || 99));
    return modules.map((m) => ({
      module: m,
      total: catalogue.filter((p) => (p.module || p.code.split('.')[0]) === m).length,
      items: visible.filter((p) => (p.module || p.code.split('.')[0]) === m)
        .sort((a, b) => a.resource.localeCompare(b.resource) || rank(a.action) - rank(b.action) || a.code.localeCompare(b.code)),
    }));
  }, [catalogue, filter, onlySelected, onlySensitive, selected]);

  // Thay đổi so với máy chủ – cho bước xem lại.
  const changes = useMemo(() => {
    const before = new Map((detail.data?.permissions ?? []).map((p) => [p.permissionId, normalizePolicy(p.scopePolicy)]));
    const added = [...selected.keys()].filter((id) => !before.has(id)).map((id) => byId.get(id)).filter((p): p is Permission => !!p);
    const removed = [...before.keys()].filter((id) => !selected.has(id)).map((id) => byId.get(id)).filter((p): p is Permission => !!p);
    const policy = [...selected].filter(([id, v]) => before.has(id) && before.get(id) !== v).map(([id, v]) => ({ p: byId.get(id), from: before.get(id)!, to: v }))
      .filter((x): x is { p: Permission; from: string; to: string } => !!x.p);
    return { added, removed, policy, count: added.length + removed.length + policy.length };
  }, [selected, detail.data, byId]);

  const toggle = (ids: string[], on: boolean) =>
    setSelected((prev) => {
      const next = new Map(prev);
      ids.forEach((id) => (on ? next.set(id, prev.get(id) ?? 'Assignment') : next.delete(id)));
      return next;
    });

  const applyTemplate = () => {
    const t = templates.data?.find((x) => x.code === templateCode);
    if (!t) return;
    const next = new Map<string, string>();
    t.modules.forEach((m) => m.permissionCodes.forEach((code) => { const p = byCode.get(code); if (p) next.set(p.id, m.policy); }));
    t.extraPermissionCodes.forEach((code) => { const p = byCode.get(code); if (p && !next.has(p.id)) next.set(p.id, 'Assignment'); });
    setSelected(next);
    setTemplateOpen(false);
    message.info(r.templateApplied(t.name, next.size), 6);
  };

  const save = async () => {
    if (!detail.data) return;
    setSaving(true);
    setError(null);
    try {
      await unwrap(
        api.PUT('/api/v1/Role/{id}/Permissions', {
          params: { path: { id: detail.data.id } },
          body: { permissions: [...selected].map(([permissionId, scopePolicy]) => ({ permissionId, scopePolicy })) },
          headers: ifMatch(detail.data.rowVersion),
        }),
      );
      await queryClient.invalidateQueries({ queryKey: ['role'] });
      setReviewing(false);
      message.success(tx.common.saved);
    } catch (e) {
      // 412: tập quyền đã bị người khác đổi – tải lại bản mới, giữ lựa chọn hiện tại để người dùng xem lại rồi lưu.
      if (e instanceof ApiError && e.isVersionConflict) {
        keepSelection.current = true;
        await detail.refetch();
        setError(`${tx.errors.conflictTitle}. ${tx.errors.conflictBody}`);
      } else {
        setError(errorMessage(e));
      }
      setReviewing(false);
    } finally {
      setSaving(false);
    }
  };

  const chosenTemplate = templates.data?.find((x) => x.code === templateCode);

  return (
    <Drawer
      open={role !== null}
      onClose={onClose}
      width={1000}
      title={role ? `${r.permissions} · ${role.code} – ${role.name}` : ''}
      extra={canEdit && (
        <Space>
          <Button onClick={() => setTemplateOpen(true)}>{r.template}</Button>
          <Button type="primary" onClick={() => setReviewing(true)} disabled={!detail.data}>{tx.common.save}</Button>
        </Space>
      )}
    >
      {error && <Alert type="warning" showIcon message={error} style={{ marginBottom: 16 }} />}
      {detail.error && <Alert type="error" showIcon message={errorMessage(detail.error)} style={{ marginBottom: 16 }} />}
      <Alert type="info" showIcon message={r.intro} style={{ marginBottom: 12 }} />
      <Space wrap style={{ marginBottom: 16 }}>
        <Input.Search allowClear placeholder={r.filter} onSearch={setFilter} onChange={(e) => !e.target.value && setFilter('')} style={{ width: 320 }} />
        <Space size={4}><Switch size="small" checked={onlySelected} onChange={setOnlySelected} aria-label={r.onlySelected} />{r.onlySelected}</Space>
        <Space size={4}><Switch size="small" checked={onlySensitive} onChange={setOnlySensitive} aria-label={r.onlySensitive} />{r.onlySensitive}</Space>
        <Typography.Text type="secondary">{r.selected(selected.size)}</Typography.Text>
      </Space>
      {groups.length === 0 && !all.isFetching && <Empty />}
      <Collapse
        size="small"
        defaultActiveKey={[]}
        items={groups.map((g) => {
          const ids = g.items.map((p) => p.id);
          const chosen = catalogue.filter((p) => (p.module || p.code.split('.')[0]) === g.module && selected.has(p.id)).length;
          const allOn = ids.length > 0 && ids.every((id) => selected.has(id));
          return {
            key: g.module,
            label: (
              <Space>
                <Typography.Text strong>{r.modules[g.module] ?? g.module}</Typography.Text>
                <Typography.Text type="secondary">{r.moduleCount(chosen, g.total)}</Typography.Text>
              </Space>
            ),
            extra: canEdit && (
              <span onClick={(e) => e.stopPropagation()}>
                <Checkbox checked={allOn} indeterminate={!allOn && ids.some((id) => selected.has(id))} onChange={(e) => toggle(ids, e.target.checked)}>
                  {r.selectModule}
                </Checkbox>
              </span>
            ),
            children: FUNCTION_ORDER.map((fn) => ({ fn, items: g.items.filter((p) => permissionFunction(p) === fn) })).filter((x) => x.items.length > 0).map(({ fn, items }) => {
              const fnIds = items.map((p) => p.id);
              const fnAll = fnIds.every((id) => selected.has(id));
              return (
              <div key={fn} data-function-group={fn} style={{ marginBottom: 8 }}>
                <Space style={{ padding: '4px 0', borderBottom: '1px solid rgba(128,128,128,0.2)', width: '100%', justifyContent: 'space-between' }}>
                  <Typography.Text strong type={fn === 'sensitive' ? 'warning' : undefined}>{r.functions[fn]} <Typography.Text type="secondary">({items.filter((p) => selected.has(p.id)).length}/{items.length})</Typography.Text></Typography.Text>
                  {canEdit && (
                    <Checkbox checked={fnAll} indeterminate={!fnAll && fnIds.some((id) => selected.has(id))} onChange={(e) => toggle(fnIds, e.target.checked)}>
                      {r.selectGroup}
                    </Checkbox>
                  )}
                </Space>
              <List<Permission>
                size="small"
                dataSource={items}
                renderItem={(p) => {
                  const on = selected.has(p.id);
                  return (
                    <List.Item
                      data-permission={p.code}
                      extra={on && (
                        <Tooltip title={r.policyHint}>
                          <Select
                            size="small"
                            style={{ width: 190 }}
                            disabled={!canEdit}
                            aria-label={`${r.policy} ${p.name}`}
                            value={selected.get(p.id)}
                            onChange={(v: string) => setSelected((prev) => new Map(prev).set(p.id, v))}
                            options={POLICIES.map((x) => ({ value: x, label: <Tooltip title={r.policyHelp[x]} placement="left">{r.policies[x]}</Tooltip> }))}
                          />
                        </Tooltip>
                      )}
                    >
                      <Space align="start">
                        <Checkbox checked={on} disabled={!canEdit} onChange={(e) => toggle([p.id], e.target.checked)} aria-label={p.name} />
                        <div>
                          <Space size={4} wrap>
                            <Typography.Text strong>{p.name}</Typography.Text>
                            <PermissionTags p={p} />
                          </Space>
                          {p.description && <div><Typography.Text type="secondary">{p.description}</Typography.Text></div>}
                          <Typography.Text type="secondary" style={{ fontSize: 11 }} code>{p.code}</Typography.Text>
                        </div>
                      </Space>
                    </List.Item>
                  );
                }}
              />
              </div>
              );
            }),
          };
        })}
      />

      <Modal open={reviewing} title={r.review} width={720} onCancel={() => setReviewing(false)} okText={r.confirmSave} confirmLoading={saving}
        okButtonProps={{ disabled: changes.count === 0 }} onOk={() => void save()}>
        {changes.count === 0 ? <Empty description={r.noChanges} /> : (
          <Space direction="vertical" style={{ width: '100%' }}>
            <Typography.Text type="secondary">{r.reviewIntro}</Typography.Text>
            {changes.added.some((p) => p.sensitive) && <Alert type="warning" showIcon message={r.sensitiveWarning(changes.added.filter((p) => p.sensitive).length)} />}
            {changes.added.length > 0 && (
              <List size="small" header={<Typography.Text strong>{r.added(changes.added.length)}</Typography.Text>} dataSource={changes.added}
                renderItem={(p) => <List.Item>{`+ ${r.modules[p.module] ?? p.module}: ${p.name}`} <PermissionTags p={p} /></List.Item>} />
            )}
            {changes.removed.length > 0 && (
              <List size="small" header={<Typography.Text strong>{r.removed(changes.removed.length)}</Typography.Text>} dataSource={changes.removed}
                renderItem={(p) => <List.Item>{`− ${r.modules[p.module] ?? p.module}: ${p.name}`}</List.Item>} />
            )}
            {changes.policy.length > 0 && (
              <List size="small" header={<Typography.Text strong>{r.policyChanged(changes.policy.length)}</Typography.Text>} dataSource={changes.policy}
                renderItem={(x) => <List.Item>{`${x.p.name}: ${r.policies[x.from]} → ${r.policies[x.to]}`}</List.Item>} />
            )}
          </Space>
        )}
      </Modal>

      <Modal open={templateOpen} title={r.template} width={760} onCancel={() => setTemplateOpen(false)} okText={r.templateApply}
        okButtonProps={{ disabled: !chosenTemplate }} onOk={applyTemplate}>
        <Space direction="vertical" style={{ width: '100%' }}>
          <Alert type="info" showIcon message={r.templateHint} description={r.templateRules} />
          <Select<string> style={{ width: '100%' }} loading={templates.isFetching} value={templateCode} onChange={setTemplateCode} aria-label={r.template}
            options={(templates.data ?? []).map((t: Template) => ({ value: t.code, label: `${t.code} – ${t.name}` }))} />
          {chosenTemplate && (
            <List size="small" header={<Typography.Text strong>{r.templateCell}</Typography.Text>} dataSource={chosenTemplate.modules}
              renderItem={(m) => (
                <List.Item>
                  <Space direction="vertical" size={0}>
                    <Typography.Text>{`${r.modules[m.module] ?? m.module}: ${m.actions} · ${m.scope}`}</Typography.Text>
                    <Typography.Text type="secondary">{tx.misc.permissionsCount(m.permissionCodes.length, r.policies[m.policy])}</Typography.Text>
                  </Space>
                </List.Item>
              )} />
          )}
        </Space>
      </Modal>
    </Drawer>
  );
}
